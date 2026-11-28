using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LibraryDomainModel
{
    public class DomainValidationException : Exception
    {
        public string PropertyName { get; }

        public DomainValidationException(string propertyName, string message)
            : base(message)
        {
            PropertyName = propertyName;
        }
    }

    public class LibraryOperationException : Exception
    {
        public Guid EntityId { get; }

        public LibraryOperationException(Guid entityId, string message)
            : base(message)
        {
            EntityId = entityId;
        }
    }

    public class EntityNotFoundException : Exception
    {
        public string EntityType { get; }
        public Guid EntityId { get; }

        public EntityNotFoundException(string entityType, Guid entityId)
            : base($"Сутність типу '{entityType}' з ідентифікатором {entityId} не знайдено.")
        {
            EntityType = entityType;
            EntityId = entityId;
        }
    }

    public class Result<T>
    {
        public bool IsSuccess { get; }
        public T Value { get; }
        public string ErrorMessage { get; }
        public string ErrorType { get; }

        private Result(bool isSuccess, T value, string errorMessage, string errorType)
        {
            IsSuccess = isSuccess;
            Value = value;
            ErrorMessage = errorMessage;
            ErrorType = errorType;
        }

        public static Result<T> Success(T value)
        {
            return new Result<T>(true, value, null, null);
        }

        public static Result<T> Failure(string errorMessage, string errorType = "OperationError")
        {
            return new Result<T>(false, default, errorMessage, errorType);
        }
    }

    public interface IRepository<T> : IEnumerable<T> where T : Entity
    {
        int Count { get; }
        void Add(T entity);
        T GetById(Guid id);
        Result<T> TryGetById(Guid id);
        bool Remove(Guid id);
    }

    public interface IErrorLogger
    {
        string LogFilePath { get; }
        void LogInfo(string operationName, string message);
        void LogError(string operationName, Exception exception);
        IReadOnlyList<string> ReadAllLogs();
    }

    public class FileErrorLogger : IErrorLogger
    {
        private readonly string _logFilePath;
        private readonly object _fileLock = new object();

        public string LogFilePath => _logFilePath;

        public FileErrorLogger(string logFilePath)
        {
            if (string.IsNullOrWhiteSpace(logFilePath))
                throw new ArgumentException("Шлях до лог-файлу не може бути порожнім.", nameof(logFilePath));

            _logFilePath = Path.GetFullPath(logFilePath);
            string directory = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        public void LogInfo(string operationName, string message)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [INFO] Операція: {operationName}");
            sb.AppendLine($"  Повідомлення: {message}");
            sb.AppendLine(new string('-', 70));

            WriteEntry(sb.ToString());
        }

        public void LogError(string operationName, Exception exception)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [ERROR] Операція: {operationName}");
            sb.AppendLine($"  Тип помилки: {exception.GetType().FullName}");
            sb.AppendLine($"  Повідомлення: {exception.Message}");

            if (exception is DomainValidationException valEx)
            {
                sb.AppendLine($"  Поле валідації: {valEx.PropertyName}");
            }
            else if (exception is LibraryOperationException opEx)
            {
                sb.AppendLine($"  Ідентифікатор сутності: {opEx.EntityId}");
            }
            else if (exception is EntityNotFoundException notFoundEx)
            {
                sb.AppendLine($"  Тип сутності: {notFoundEx.EntityType}, Id: {notFoundEx.EntityId}");
            }

            sb.AppendLine("  Діагностична інформація винятку:");
            sb.AppendLine($"  {exception}");
            sb.AppendLine(new string('-', 70));

            WriteEntry(sb.ToString());
        }

        public IReadOnlyList<string> ReadAllLogs()
        {
            lock (_fileLock)
            {
                if (!File.Exists(_logFilePath))
                    return Array.Empty<string>();

                return File.ReadAllLines(_logFilePath, Encoding.UTF8);
            }
        }

        private void WriteEntry(string text)
        {
            lock (_fileLock)
            {
                File.AppendAllText(_logFilePath, text, Encoding.UTF8);
            }
        }
    }

    public class SafeOperationExecutor
    {
        private readonly IErrorLogger _logger;

        public SafeOperationExecutor(IErrorLogger logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public Result<T> Execute<T>(string operationName, Func<T> operation)
        {
            if (operation is null)
                throw new ArgumentNullException(nameof(operation));

            try
            {
                T result = operation();
                _logger.LogInfo(operationName, "Операцію виконано успішно.");
                return Result<T>.Success(result);
            }
            catch (DomainValidationException ex)
            {
                _logger.LogError(operationName, ex);
                return Result<T>.Failure(ex.Message, nameof(DomainValidationException));
            }
            catch (EntityNotFoundException ex)
            {
                _logger.LogError(operationName, ex);
                return Result<T>.Failure(ex.Message, nameof(EntityNotFoundException));
            }
            catch (LibraryOperationException ex)
            {
                _logger.LogError(operationName, ex);
                return Result<T>.Failure(ex.Message, nameof(LibraryOperationException));
            }
            catch (Exception ex)
            {
                _logger.LogError(operationName, ex);
                return Result<T>.Failure($"Непередбачена системна помилка: {ex.Message}", ex.GetType().Name);
            }
        }

        public Result<bool> Execute(string operationName, Action operation)
        {
            if (operation is null)
                throw new ArgumentNullException(nameof(operation));

            return Execute(operationName, () =>
            {
                operation();
                return true;
            });
        }
    }

    public static class IdGenerator
    {
        private static int _ticketCounter = 0;

        public static Guid GenerateGuid()
        {
            return Guid.NewGuid();
        }

        public static string GenerateNextTicketNumber()
        {
            _ticketCounter++;
            return $"LIB-{DateTime.Now.Year}-{_ticketCounter:D4}";
        }
    }

    public static class Guard
    {
        public static void AgainstNullOrWhiteSpace(string value, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new DomainValidationException(paramName, $"Поле '{paramName}' не може бути порожнім або складатися лише з пробілів.");
        }

        public static void AgainstNonPositive(int value, string paramName)
        {
            if (value <= 0)
                throw new DomainValidationException(paramName, $"Поле '{paramName}' має бути більшим за нуль (отримано: {value}).");
        }

        public static void AgainstOutOfRange(int value, int min, int max, string paramName)
        {
            if (value < min || value > max)
                throw new DomainValidationException(paramName, $"Поле '{paramName}' має бути в межах від {min} до {max} (отримано: {value}).");
        }

        public static void AgainstNull<T>(T value, string paramName) where T : class
        {
            if (value is null)
                throw new DomainValidationException(paramName, $"Об'єкт '{paramName}' не може дорівнювати null.");
        }
    }

    public abstract class Entity
    {
        private readonly Guid _id;

        public Guid Id => _id;

        protected Entity()
        {
            _id = IdGenerator.GenerateGuid();
        }
    }

    public abstract class LibraryItem : Entity
    {
        private string _title;
        private int _publicationYear;
        private bool _isAvailable;

        public string Title
        {
            get => _title;
            set
            {
                Guard.AgainstNullOrWhiteSpace(value, nameof(Title));
                _title = value;
            }
        }

        public int PublicationYear
        {
            get => _publicationYear;
            set
            {
                Guard.AgainstOutOfRange(value, 1450, DateTime.Now.Year, nameof(PublicationYear));
                _publicationYear = value;
            }
        }

        public bool IsAvailable
        {
            get => _isAvailable;
            private set => _isAvailable = value;
        }

        protected LibraryItem(string title, int publicationYear)
        {
            Title = title;
            PublicationYear = publicationYear;
            IsAvailable = true;
        }

        public void MarkAsBorrowed()
        {
            if (!IsAvailable)
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже видано іншому читачу.");

            IsAvailable = false;
        }

        public void MarkAsReturned()
        {
            if (IsAvailable)
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже знаходиться у фонді бібліотеки.");

            IsAvailable = true;
        }

        public virtual string GetInfo()
        {
            string status = IsAvailable ? "Доступно" : "Видано";
            return $"[{Id.ToString().Substring(0, 8)}] \"{Title}\" ({PublicationYear}) — {status}";
        }
    }

    public class Book : LibraryItem
    {
        private string _author;
        private int _pageCount;

        public string Author
        {
            get => _author;
            set
            {
                Guard.AgainstNullOrWhiteSpace(value, nameof(Author));
                _author = value;
            }
        }

        public int PageCount
        {
            get => _pageCount;
            set
            {
                Guard.AgainstNonPositive(value, nameof(PageCount));
                _pageCount = value;
            }
        }

        public Book(string title, int publicationYear, string author, int pageCount)
            : base(title, publicationYear)
        {
            Author = author;
            PageCount = pageCount;
        }

        public override string GetInfo()
        {
            return $"{base.GetInfo()} | Книга | Автор: {Author}, Сторінок: {PageCount}";
        }
    }

    public class Reader : Entity
    {
        private string _fullName;
        private string _ticketNumber;
        private bool _isActive;

        public string FullName
        {
            get => _fullName;
            set
            {
                Guard.AgainstNullOrWhiteSpace(value, nameof(FullName));
                _fullName = value;
            }
        }

        public string TicketNumber
        {
            get => _ticketNumber;
            private set => _ticketNumber = value;
        }

        public bool IsActive
        {
            get => _isActive;
            set => _isActive = value;
        }

        public Reader(string fullName)
        {
            FullName = fullName;
            TicketNumber = IdGenerator.GenerateNextTicketNumber();
            IsActive = true;
        }

        public string GetReaderInfo()
        {
            string state = IsActive ? "Активний" : "Заблокований";
            return $"[{Id.ToString().Substring(0, 8)}] {FullName} | Квиток: {TicketNumber} | Статус: {state}";
        }
    }

    public class LoanRecord : Entity
    {
        public Guid ItemId { get; }
        public Guid ReaderId { get; }
        public DateTime BorrowedAt { get; }
        public DateTime DueDate { get; }
        public DateTime? ReturnedAt { get; private set; }
        public bool IsClosed => ReturnedAt.HasValue;

        public LoanRecord(Guid itemId, Guid readerId, int loanDays)
        {
            Guard.AgainstNonPositive(loanDays, nameof(loanDays));
            ItemId = itemId;
            ReaderId = readerId;
            BorrowedAt = DateTime.Now;
            DueDate = BorrowedAt.AddDays(loanDays);
        }

        public void Close()
        {
            if (IsClosed)
                throw new LibraryOperationException(Id, "Запис видачі вже закрито.");

            ReturnedAt = DateTime.Now;
        }
    }

    public class DomainCollection<T> : IRepository<T> where T : Entity
    {
        private T[] _items;
        private int _count;

        public int Count => _count;

        public DomainCollection(int initialCapacity = 4)
        {
            Guard.AgainstNonPositive(initialCapacity, nameof(initialCapacity));
            _items = new T[initialCapacity];
            _count = 0;
        }

        public void Add(T entity)
        {
            Guard.AgainstNull(entity, nameof(entity));

            for (int i = 0; i < _count; i++)
            {
                if (_items[i].Id == entity.Id)
                    throw new LibraryOperationException(entity.Id, $"Сутність із Id {entity.Id} вже зареєстрована у колекції.");
            }

            if (_count == _items.Length)
            {
                T[] expanded = new T[_items.Length * 2];
                Array.Copy(_items, expanded, _count);
                _items = expanded;
            }

            _items[_count++] = entity;
        }

        public T GetById(Guid id)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_items[i].Id == id)
                    return _items[i];
            }
            return null;
        }

        public Result<T> TryGetById(Guid id)
        {
            T entity = GetById(id);
            if (entity is null)
                return Result<T>.Failure($"Сутність із ідентифікатором {id} не знайдено.");

            return Result<T>.Success(entity);
        }

        public bool Remove(Guid id)
        {
            int index = -1;
            for (int i = 0; i < _count; i++)
            {
                if (_items[i].Id == id)
                {
                    index = i;
                    break;
                }
            }

            if (index == -1)
                return false;

            for (int i = index; i < _count - 1; i++)
            {
                _items[i] = _items[i + 1];
            }

            _items[--_count] = null;
            return true;
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < _count; i++)
            {
                yield return _items[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    public class LibraryManagementService
    {
        private const int MaxActiveLoansPerReader = 2;

        private readonly IRepository<LibraryItem> _itemRepository;
        private readonly IRepository<Reader> _readerRepository;
        private readonly IRepository<LoanRecord> _loanRepository;

        public LibraryManagementService(
            IRepository<LibraryItem> itemRepository,
            IRepository<Reader> readerRepository,
            IRepository<LoanRecord> loanRepository)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));
            Guard.AgainstNull(loanRepository, nameof(loanRepository));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
            _loanRepository = loanRepository;
        }

        public Book CreateBook(string title, int publicationYear, string author, int pageCount)
        {
            Book book = new Book(title, publicationYear, author, pageCount);

            bool duplicateExists = _itemRepository
                .OfType<Book>()
                .Any(b => b.Title.Equals(book.Title.Trim(), StringComparison.OrdinalIgnoreCase) &&
                          b.Author.Equals(book.Author.Trim(), StringComparison.OrdinalIgnoreCase));

            if (duplicateExists)
                throw new LibraryOperationException(book.Id, $"Книга \"{book.Title}\" автора {book.Author} вже існує в каталозі.");

            _itemRepository.Add(book);
            return book;
        }

        public Reader RegisterReader(string fullName)
        {
            Reader reader = new Reader(fullName);

            bool duplicateExists = _readerRepository
                .Any(r => r.FullName.Equals(reader.FullName.Trim(), StringComparison.OrdinalIgnoreCase));

            if (duplicateExists)
                throw new LibraryOperationException(reader.Id, $"Читач \"{reader.FullName}\" вже зареєстрований у системі.");

            _readerRepository.Add(reader);
            return reader;
        }

        public void BlockReader(Guid readerId)
        {
            Reader reader = _readerRepository.GetById(readerId)
                ?? throw new EntityNotFoundException(nameof(Reader), readerId);

            reader.IsActive = false;
        }

        public LoanRecord IssueItemToReader(Guid itemId, Guid readerId, int loanDays = 14)
        {
            LibraryItem item = _itemRepository.GetById(itemId)
                ?? throw new EntityNotFoundException(nameof(LibraryItem), itemId);

            Reader reader = _readerRepository.GetById(readerId)
                ?? throw new EntityNotFoundException(nameof(Reader), readerId);

            if (!reader.IsActive)
                throw new LibraryOperationException(reader.Id, $"Читач {reader.FullName} має заблокований квиток і не може брати видання.");

            int activeLoans = _loanRepository.Count(l => l.ReaderId == readerId && !l.IsClosed);
            if (activeLoans >= MaxActiveLoansPerReader)
                throw new LibraryOperationException(reader.Id, $"Перевищено ліміт активних видач для читача {reader.FullName} (максимум {MaxActiveLoansPerReader}).");

            LoanRecord loan = new LoanRecord(item.Id, reader.Id, loanDays);
            item.MarkAsBorrowed();
            _loanRepository.Add(loan);

            return loan;
        }

        public LoanRecord ReturnItemByLoanId(Guid loanId)
        {
            LoanRecord loan = _loanRepository.GetById(loanId)
                ?? throw new EntityNotFoundException(nameof(LoanRecord), loanId);

            LibraryItem item = _itemRepository.GetById(loan.ItemId)
                ?? throw new EntityNotFoundException(nameof(LibraryItem), loan.ItemId);

            loan.Close();
            item.MarkAsReturned();
            return loan;
        }

        public IReadOnlyList<LibraryItem> GetAllItems() => _itemRepository.ToList();
        public IReadOnlyList<Reader> GetAllReaders() => _readerRepository.ToList();
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            string logFilePath = Path.Combine(Path.GetTempPath(), $"library_errors_{Guid.NewGuid():N}.log");
            IErrorLogger logger = new FileErrorLogger(logFilePath);
            SafeOperationExecutor safeExecutor = new SafeOperationExecutor(logger);

            IRepository<LibraryItem> itemRepo = new DomainCollection<LibraryItem>();
            IRepository<Reader> readerRepo = new DomainCollection<Reader>();
            IRepository<LoanRecord> loanRepo = new DomainCollection<LoanRecord>();

            LibraryManagementService service = new LibraryManagementService(itemRepo, readerRepo, loanRepo);

            try
            {
                Console.WriteLine("=== 1. ШТАТНІ ОПЕРАЦІЇ ЧЕРЕЗ SAFE OPERATION EXECUTOR ===");

                var book1Res = safeExecutor.Execute(
                    "Реєстрація книги 'Чистий код'",
                    () => service.CreateBook("Чистий код", 2008, "Роберт Мартін", 464));
                PrintResult(book1Res, b => $"Успіх: {b.GetInfo()}");

                var book2Res = safeExecutor.Execute(
                    "Реєстрація книги 'Рефакторинг'",
                    () => service.CreateBook("Рефакторинг", 2018, "Мартін Фаулер", 448));
                PrintResult(book2Res, b => $"Успіх: {b.GetInfo()}");

                var reader1Res = safeExecutor.Execute(
                    "Реєстрація читача 'Олександр Коваленко'",
                    () => service.RegisterReader("Олександр Коваленко"));
                PrintResult(reader1Res, r => $"Успіх: {r.GetReaderInfo()}");

                var reader2Res = safeExecutor.Execute(
                    "Реєстрація читача 'Марія Бондаренко'",
                    () => service.RegisterReader("Марія Бондаренко"));
                PrintResult(reader2Res, r => $"Успіх: {r.GetReaderInfo()}");

                Console.WriteLine("\n=== 2. МОДЕЛЮВАННЯ ТИПОВИХ ПОМИЛОК ПРЕДМЕТНОЇ ОБЛАСТІ ===");

                var invalidBookRes = safeExecutor.Execute(
                    "Створення книги з некоректними параметрами",
                    () => service.CreateBook("   ", 2025, "Невідомий автор", -10));
                PrintResult(invalidBookRes, _ => string.Empty);

                var futureYearRes = safeExecutor.Execute(
                    "Створення книги з роком видання у майбутньому",
                    () => service.CreateBook("Книга майбутнього", DateTime.Now.Year + 5, "Автор", 200));
                PrintResult(futureYearRes, _ => string.Empty);

                var duplicateBookRes = safeExecutor.Execute(
                    "Повторне додавання дубліката книги",
                    () => service.CreateBook("Чистий код", 2008, "Роберт Мартін", 464));
                PrintResult(duplicateBookRes, _ => string.Empty);

                var validLoanRes = safeExecutor.Execute(
                    "Оформлення видачі книги 'Чистий код' читачу №1",
                    () => service.IssueItemToReader(book1Res.Value.Id, reader1Res.Value.Id, 14));
                PrintResult(validLoanRes, l => $"Успіх: оформлено запис видачі [{l.Id.ToString().Substring(0, 8)}]");

                var doubleBorrowRes = safeExecutor.Execute(
                    "Спроба видати вже зайняту книгу читачу №2",
                    () => service.IssueItemToReader(book1Res.Value.Id, reader2Res.Value.Id, 14));
                PrintResult(doubleBorrowRes, _ => string.Empty);

                var missingEntityRes = safeExecutor.Execute(
                    "Спроба видати неіснуюче видання",
                    () => service.IssueItemToReader(Guid.NewGuid(), reader2Res.Value.Id, 14));
                PrintResult(missingEntityRes, _ => string.Empty);

                safeExecutor.Execute("Блокування читача №2", () => service.BlockReader(reader2Res.Value.Id));
                var blockedReaderLoanRes = safeExecutor.Execute(
                    "Спроба видати книгу заблокованому читачу",
                    () => service.IssueItemToReader(book2Res.Value.Id, reader2Res.Value.Id, 14));
                PrintResult(blockedReaderLoanRes, _ => string.Empty);

                Console.WriteLine("\n=== 3. ПІДТВЕРДЖЕННЯ ПРАЦЕЗДАТНОСТІ СИСТЕМИ ПІСЛЯ ПОМИЛОК ===");

                var returnRes = safeExecutor.Execute(
                    "Повернення книги 'Чистий код' до фонду",
                    () => service.ReturnItemByLoanId(validLoanRes.Value.Id));
                PrintResult(returnRes, _ => "Успіх: книгу повернуто до фонду.");

                var doubleReturnRes = safeExecutor.Execute(
                    "Повторне повернення вже закритої видачі",
                    () => service.ReturnItemByLoanId(validLoanRes.Value.Id));
                PrintResult(doubleReturnRes, _ => string.Empty);

                Console.WriteLine($"\nАктуальний стан каталогу (успішно збережено записів: {service.GetAllItems().Count}):");
                foreach (var item in service.GetAllItems())
                {
                    Console.WriteLine($" - {item.GetInfo()}");
                }

                Console.WriteLine("\n=== 4. ВМІСТ СФОРМОВАНОГО ЛОГ-ФАЙЛУ (ПЕРШІ ЗАПИСИ ПОМИЛОК) ===");
                Console.WriteLine($"Шлях до логу: {logger.LogFilePath}\n");

                IReadOnlyList<string> logLines = logger.ReadAllLogs();
                Console.WriteLine($"Всього рядків у журналі: {logLines.Count}");
                foreach (string line in logLines.Take(32))
                {
                    Console.WriteLine(line);
                }
            }
            finally
            {
                if (File.Exists(logFilePath))
                {
                    File.Delete(logFilePath);
                }
            }
        }

        static void PrintResult<T>(Result<T> result, Func<T, string> onSuccess)
        {
            if (result.IsSuccess)
            {
                Console.WriteLine($"  [OK] {onSuccess(result.Value)}");
            }
            else
            {
                Console.WriteLine($"  [ПЕРЕХОПЛЕНО ПОМИЛКУ | {result.ErrorType}]: {result.ErrorMessage}");
            }
        }
    }
}