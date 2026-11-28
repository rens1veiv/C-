using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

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

    public enum LibraryEventType
    {
        ItemCreated,
        ReaderRegistered,
        LoanIssued,
        LoanReturned,
        ReportExported,
        OperationFailedOrCancelled
    }

    public class LibraryDomainEventArgs : EventArgs
    {
        public LibraryEventType EventType { get; }
        public string EntityType { get; }
        public Guid? EntityId { get; }
        public string Message { get; }
        public DateTime OccurredAt { get; }

        public LibraryDomainEventArgs(LibraryEventType eventType, string entityType, Guid? entityId, string message)
        {
            EventType = eventType;
            EntityType = entityType;
            EntityId = entityId;
            Message = message;
            OccurredAt = DateTime.Now;
        }
    }

    public interface ILibraryEventPublisher
    {
        event EventHandler<LibraryDomainEventArgs> DomainEventOccurred;
    }

    public interface IAsyncRepository<T> : IEnumerable<T> where T : Entity
    {
        int Count { get; }
        void Add(T entity);
        T FindById(Guid id);
        Task<T> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default);
    }

    public interface IAsyncErrorLogger
    {
        string LogFilePath { get; }
        Task LogInfoAsync(string operationName, string message, CancellationToken cancellationToken = default);
        Task LogErrorAsync(string operationName, Exception exception, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<string>> ReadAllLogsAsync(CancellationToken cancellationToken = default);
    }

    public class AsyncFileErrorLogger : IAsyncErrorLogger
    {
        private readonly string _logFilePath;
        private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);

        public string LogFilePath => _logFilePath;

        public AsyncFileErrorLogger(string logFilePath)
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

        public Task LogInfoAsync(string operationName, string message, CancellationToken cancellationToken = default)
        {
            string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [INFO] [{operationName}] {message}{Environment.NewLine}";
            return WriteLineInternalAsync(entry, cancellationToken);
        }

        public Task LogErrorAsync(string operationName, Exception exception, CancellationToken cancellationToken = default)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [ERROR] [{operationName}] {exception.GetType().Name}: {exception.Message}");
            return WriteLineInternalAsync(sb.ToString(), cancellationToken);
        }

        public async Task<IReadOnlyList<string>> ReadAllLogsAsync(CancellationToken cancellationToken = default)
        {
            await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!File.Exists(_logFilePath))
                    return Array.Empty<string>();

                return await File.ReadAllLinesAsync(_logFilePath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        private async Task WriteLineInternalAsync(string content, CancellationToken cancellationToken)
        {
            await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await File.AppendAllTextAsync(_logFilePath, content, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _writeLock.Release();
            }
        }
    }

    public class AsyncSafeOperationExecutor
    {
        private readonly IAsyncErrorLogger _logger;

        public AsyncSafeOperationExecutor(IAsyncErrorLogger logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<Result<T>> ExecuteAsync<T>(
            string operationName,
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            if (operation is null)
                throw new ArgumentNullException(nameof(operation));

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                T result = await operation(cancellationToken).ConfigureAwait(false);
                await _logger.LogInfoAsync(operationName, "Асинхронну операцію успішно завершено.", CancellationToken.None).ConfigureAwait(false);
                return Result<T>.Success(result);
            }
            catch (OperationCanceledException ex)
            {
                await _logger.LogErrorAsync(operationName, ex, CancellationToken.None).ConfigureAwait(false);
                return Result<T>.Failure("Операцію було скасовано за запитом користувача або таймаутом.", nameof(OperationCanceledException));
            }
            catch (DomainValidationException ex)
            {
                await _logger.LogErrorAsync(operationName, ex, CancellationToken.None).ConfigureAwait(false);
                return Result<T>.Failure(ex.Message, nameof(DomainValidationException));
            }
            catch (EntityNotFoundException ex)
            {
                await _logger.LogErrorAsync(operationName, ex, CancellationToken.None).ConfigureAwait(false);
                return Result<T>.Failure(ex.Message, nameof(EntityNotFoundException));
            }
            catch (LibraryOperationException ex)
            {
                await _logger.LogErrorAsync(operationName, ex, CancellationToken.None).ConfigureAwait(false);
                return Result<T>.Failure(ex.Message, nameof(LibraryOperationException));
            }
            catch (Exception ex)
            {
                await _logger.LogErrorAsync(operationName, ex, CancellationToken.None).ConfigureAwait(false);
                return Result<T>.Failure($"Системна помилка вводу/виводу: {ex.Message}", ex.GetType().Name);
            }
        }
    }

    public static class IdGenerator
    {
        private static int _ticketCounter = 0;

        public static Guid GenerateGuid() => Guid.NewGuid();

        public static string GenerateNextTicketNumber()
        {
            int next = Interlocked.Increment(ref _ticketCounter);
            return $"LIB-{DateTime.Now.Year}-{next:D4}";
        }
    }

    public static class Guard
    {
        public static void AgainstNullOrWhiteSpace(string value, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new DomainValidationException(paramName, $"Поле '{paramName}' не може бути порожнім.");
        }

        public static void AgainstNonPositive(int value, string paramName)
        {
            if (value <= 0)
                throw new DomainValidationException(paramName, $"Поле '{paramName}' має бути більшим за нуль.");
        }

        public static void AgainstOutOfRange(int value, int min, int max, string paramName)
        {
            if (value < min || value > max)
                throw new DomainValidationException(paramName, $"Поле '{paramName}' має бути в межах [{min}..{max}].");
        }

        public static void AgainstNull<T>(T value, string paramName) where T : class
        {
            if (value is null)
                throw new DomainValidationException(paramName, $"Об'єкт '{paramName}' не може дорівнювати null.");
        }
    }

    public abstract class Entity
    {
        public Guid Id { get; }

        protected Entity()
        {
            Id = IdGenerator.GenerateGuid();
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

        public abstract string Category { get; }

        protected LibraryItem(string title, int publicationYear)
        {
            Title = title;
            PublicationYear = publicationYear;
            IsAvailable = true;
        }

        public void MarkAsBorrowed()
        {
            if (!IsAvailable)
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже видано.");

            IsAvailable = false;
        }

        public void MarkAsReturned()
        {
            if (IsAvailable)
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже знаходиться у фонді.");

            IsAvailable = true;
        }
    }

    public class Book : LibraryItem
    {
        public string Author { get; }
        public int PageCount { get; }
        public override string Category => "Книга";

        public Book(string title, int publicationYear, string author, int pageCount)
            : base(title, publicationYear)
        {
            Guard.AgainstNullOrWhiteSpace(author, nameof(author));
            Guard.AgainstNonPositive(pageCount, nameof(pageCount));
            Author = author;
            PageCount = pageCount;
        }
    }

    public class Magazine : LibraryItem
    {
        public int IssueNumber { get; }
        public string Publisher { get; }
        public override string Category => "Журнал";

        public Magazine(string title, int publicationYear, int issueNumber, string publisher)
            : base(title, publicationYear)
        {
            Guard.AgainstNonPositive(issueNumber, nameof(issueNumber));
            Guard.AgainstNullOrWhiteSpace(publisher, nameof(publisher));
            IssueNumber = issueNumber;
            Publisher = publisher;
        }
    }

    public class Reader : Entity
    {
        public string FullName { get; }
        public string TicketNumber { get; }

        public Reader(string fullName)
        {
            Guard.AgainstNullOrWhiteSpace(fullName, nameof(fullName));
            FullName = fullName;
            TicketNumber = IdGenerator.GenerateNextTicketNumber();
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

    public class LibraryContainer<T> : IAsyncRepository<T> where T : Entity
    {
        private T[] _buffer;
        private int _count;

        public int Count => _count;

        public LibraryContainer(int initialCapacity = 4)
        {
            Guard.AgainstNonPositive(initialCapacity, nameof(initialCapacity));
            _buffer = new T[initialCapacity];
            _count = 0;
        }

        public void Add(T entity)
        {
            Guard.AgainstNull(entity, nameof(entity));

            if (FindById(entity.Id) != null)
                throw new LibraryOperationException(entity.Id, $"Сутність із Id {entity.Id} вже існує в контейнері.");

            if (_count == _buffer.Length)
            {
                T[] expanded = new T[_buffer.Length * 2];
                Array.Copy(_buffer, expanded, _count);
                _buffer = expanded;
            }

            _buffer[_count++] = entity;
        }

        public T FindById(Guid id)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_buffer[i].Id == id)
                    return _buffer[i];
            }
            return null;
        }

        public async Task<T> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(25, cancellationToken).ConfigureAwait(false);
            return FindById(id);
        }

        public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(30, cancellationToken).ConfigureAwait(false);
            return this.ToList();
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < _count; i++)
            {
                yield return _buffer[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public class LibraryAsyncService : ILibraryEventPublisher
    {
        private readonly IAsyncRepository<LibraryItem> _itemRepository;
        private readonly IAsyncRepository<Reader> _readerRepository;
        private readonly IAsyncRepository<LoanRecord> _loanRepository;

        public event EventHandler<LibraryDomainEventArgs> DomainEventOccurred;

        public LibraryAsyncService(
            IAsyncRepository<LibraryItem> itemRepository,
            IAsyncRepository<Reader> readerRepository,
            IAsyncRepository<LoanRecord> loanRepository)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));
            Guard.AgainstNull(loanRepository, nameof(loanRepository));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
            _loanRepository = loanRepository;
        }

        public async Task<Book> AddBookAsync(string title, int year, string author, int pages, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(40, cancellationToken).ConfigureAwait(false);

            Book book = new Book(title.Trim(), year, author.Trim(), pages);
            _itemRepository.Add(book);

            RaiseEvent(LibraryEventType.ItemCreated, nameof(Book), book.Id, $"Додано книгу \"{book.Title}\" ({book.Author}).");
            return book;
        }

        public async Task<Magazine> AddMagazineAsync(string title, int year, int issueNumber, string publisher, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(40, cancellationToken).ConfigureAwait(false);

            Magazine magazine = new Magazine(title.Trim(), year, issueNumber, publisher.Trim());
            _itemRepository.Add(magazine);

            RaiseEvent(LibraryEventType.ItemCreated, nameof(Magazine), magazine.Id, $"Додано журнал \"{magazine.Title}\" №{magazine.IssueNumber}.");
            return magazine;
        }

        public async Task<Reader> RegisterReaderAsync(string fullName, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(35, cancellationToken).ConfigureAwait(false);

            Reader reader = new Reader(fullName.Trim());
            _readerRepository.Add(reader);

            RaiseEvent(LibraryEventType.ReaderRegistered, nameof(Reader), reader.Id, $"Зареєстровано читача {reader.FullName} ({reader.TicketNumber}).");
            return reader;
        }

        public async Task<LoanRecord> IssueItemAsync(Guid itemId, Guid readerId, int loanDays = 14, CancellationToken cancellationToken = default)
        {
            LibraryItem item = await _itemRepository.FindByIdAsync(itemId, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(LibraryItem), itemId);

            Reader reader = await _readerRepository.FindByIdAsync(readerId, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(Reader), readerId);

            cancellationToken.ThrowIfCancellationRequested();

            LoanRecord loan = new LoanRecord(item.Id, reader.Id, loanDays);
            item.MarkAsBorrowed();
            _loanRepository.Add(loan);

            RaiseEvent(LibraryEventType.LoanIssued, nameof(LoanRecord), loan.Id, $"Видання \"{item.Title}\" видано читачу {reader.FullName}.");
            return loan;
        }

        public async Task<LoanRecord> ReturnItemAsync(Guid loanId, CancellationToken cancellationToken = default)
        {
            LoanRecord loan = await _loanRepository.FindByIdAsync(loanId, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(LoanRecord), loanId);

            LibraryItem item = await _itemRepository.FindByIdAsync(loan.ItemId, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(LibraryItem), loan.ItemId);

            cancellationToken.ThrowIfCancellationRequested();

            loan.Close();
            item.MarkAsReturned();

            RaiseEvent(LibraryEventType.LoanReturned, nameof(LoanRecord), loan.Id, $"Видання \"{item.Title}\" повернуто до фонду.");
            return loan;
        }

        private void RaiseEvent(LibraryEventType type, string entityType, Guid? entityId, string message)
        {
            DomainEventOccurred?.Invoke(this, new LibraryDomainEventArgs(type, entityType, entityId, message));
        }
    }

    public class LibraryJsonReportDto
    {
        public DateTime GeneratedAt { get; set; }
        public int TotalItems { get; set; }
        public int AvailableItems { get; set; }
        public int BorrowedItems { get; set; }
        public int TotalReaders { get; set; }
        public int TotalLoans { get; set; }
        public List<CatalogEntryDto> Catalog { get; set; }
    }

    public class CatalogEntryDto
    {
        public Guid Id { get; set; }
        public string Category { get; set; }
        public string Title { get; set; }
        public int Year { get; set; }
        public bool IsAvailable { get; set; }
    }

    public class AsyncLibraryReportingService
    {
        private readonly IAsyncRepository<LibraryItem> _items;
        private readonly IAsyncRepository<Reader> _readers;
        private readonly IAsyncRepository<LoanRecord> _loans;

        public AsyncLibraryReportingService(
            IAsyncRepository<LibraryItem> items,
            IAsyncRepository<Reader> readers,
            IAsyncRepository<LoanRecord> loans)
        {
            Guard.AgainstNull(items, nameof(items));
            Guard.AgainstNull(readers, nameof(readers));
            Guard.AgainstNull(loans, nameof(loans));

            _items = items;
            _readers = readers;
            _loans = loans;
        }

        public async Task<string> ExportAnalyticsReportToJsonAsync(
            string filePath,
            int simulatedBatchDelayMs = 150,
            CancellationToken cancellationToken = default)
        {
            Guard.AgainstNullOrWhiteSpace(filePath, nameof(filePath));
            cancellationToken.ThrowIfCancellationRequested();

            IReadOnlyList<LibraryItem> itemsSnapshot = await _items.GetAllAsync(cancellationToken).ConfigureAwait(false);
            IReadOnlyList<Reader> readersSnapshot = await _readers.GetAllAsync(cancellationToken).ConfigureAwait(false);
            IReadOnlyList<LoanRecord> loansSnapshot = await _loans.GetAllAsync(cancellationToken).ConfigureAwait(false);

            List<CatalogEntryDto> entries = new List<CatalogEntryDto>(itemsSnapshot.Count);
            foreach (LibraryItem item in itemsSnapshot)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(simulatedBatchDelayMs, cancellationToken).ConfigureAwait(false);

                entries.Add(new CatalogEntryDto
                {
                    Id = item.Id,
                    Category = item.Category,
                    Title = item.Title,
                    Year = item.PublicationYear,
                    IsAvailable = item.IsAvailable
                });
            }

            LibraryJsonReportDto report = new LibraryJsonReportDto
            {
                GeneratedAt = DateTime.Now,
                TotalItems = entries.Count,
                AvailableItems = entries.Count(e => e.IsAvailable),
                BorrowedItems = entries.Count(e => !e.IsAvailable),
                TotalReaders = readersSnapshot.Count,
                TotalLoans = loansSnapshot.Count,
                Catalog = entries.OrderBy(e => e.Title).ToList()
            };

            string fullPath = Path.GetFullPath(filePath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            JsonSerializerOptions options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            await using FileStream stream = new FileStream(
                fullPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                useAsync: true);

            await JsonSerializer.SerializeAsync(stream, report, options, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

            return fullPath;
        }

        public async Task<LibraryJsonReportDto> LoadReportFromJsonAsync(string filePath, CancellationToken cancellationToken = default)
        {
            Guard.AgainstNullOrWhiteSpace(filePath, nameof(filePath));
            cancellationToken.ThrowIfCancellationRequested();

            if (!File.Exists(filePath))
                throw new FileNotFoundException("Файл звіту не знайдено.", filePath);

            await using FileStream stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                useAsync: true);

            return await JsonSerializer.DeserializeAsync<LibraryJsonReportDto>(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
    }

    class Program
    {
        static async Task Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            string tempDir = Path.Combine(Path.GetTempPath(), $"LibraryAsyncDemo_{Guid.NewGuid():N}");
            string logPath = Path.Combine(tempDir, "async_operations.log");
            string validReportPath = Path.Combine(tempDir, "library_full_report.json");
            string cancelledReportPath = Path.Combine(tempDir, "library_cancelled_report.json");

            IAsyncErrorLogger logger = new AsyncFileErrorLogger(logPath);
            AsyncSafeOperationExecutor executor = new AsyncSafeOperationExecutor(logger);

            IAsyncRepository<LibraryItem> itemsRepo = new LibraryContainer<LibraryItem>();
            IAsyncRepository<Reader> readersRepo = new LibraryContainer<Reader>();
            IAsyncRepository<LoanRecord> loansRepo = new LibraryContainer<LoanRecord>();

            LibraryAsyncService libraryService = new LibraryAsyncService(itemsRepo, readersRepo, loansRepo);
            AsyncLibraryReportingService reportingService = new AsyncLibraryReportingService(itemsRepo, readersRepo, loansRepo);

            int eventsCounter = 0;
            libraryService.DomainEventOccurred += (_, e) =>
            {
                Interlocked.Increment(ref eventsCounter);
                Console.WriteLine($"  [Подія #{eventsCounter} | {e.EventType}]: {e.Message}");
            };

            try
            {
                Console.WriteLine("=== 1. АСИНХРОННЕ НАПОВНЕННЯ РЕПОЗИТОРІЮ ТА БІЗНЕС-ОПЕРАЦІЇ ===");

                var book1Res = await executor.ExecuteAsync(
                    "Додавання книги 'Чистий код'",
                    ct => libraryService.AddBookAsync("Чистий код", 2008, "Роберт Мартін", 464, ct));

                var book2Res = await executor.ExecuteAsync(
                    "Додавання книги 'CLR via C#'",
                    ct => libraryService.AddBookAsync("CLR via C#", 2012, "Джеффрі Ріхтер", 896, ct));

                var mag1Res = await executor.ExecuteAsync(
                    "Додавання журналу 'IEEE Software'",
                    ct => libraryService.AddMagazineAsync("IEEE Software", 2026, 3, "IEEE", ct));

                var reader1Res = await executor.ExecuteAsync(
                    "Реєстрація читача 'Олександр Коваленко'",
                    ct => libraryService.RegisterReaderAsync("Олександр Коваленко", ct));

                var loan1Res = await executor.ExecuteAsync(
                    "Асинхронна видача книги 'Чистий код'",
                    ct => libraryService.IssueItemAsync(book1Res.Value.Id, reader1Res.Value.Id, 14, ct));

                Console.WriteLine("\n=== 2. АСИНХРОННА ОБРОБКА ДОМЕННИХ ПОМИЛОК (ВАЛІДАЦІЯ ТА БІЗНЕС-ПРАВИЛА) ===");

                var invalidBookRes = await executor.ExecuteAsync(
                    "Спроба додати книгу з порожньою назвою",
                    ct => libraryService.AddBookAsync("   ", 2020, "Автор", 200, ct));
                Console.WriteLine($"  [Очікувана відмова | {invalidBookRes.ErrorType}]: {invalidBookRes.ErrorMessage}");

                var doubleLoanRes = await executor.ExecuteAsync(
                    "Спроба повторно видати вже зайняту книгу",
                    ct => libraryService.IssueItemAsync(book1Res.Value.Id, reader1Res.Value.Id, 7, ct));
                Console.WriteLine($"  [Очікувана відмова | {doubleLoanRes.ErrorType}]: {doubleLoanRes.ErrorMessage}");

                Console.WriteLine("\n=== 3. АСИНХРОННИЙ ЕКСПОРТ ТА ЧИТАННЯ ЗВІТУ (УСПІШНИЙ СЦЕНАРІЙ) ===");

                var exportSuccessRes = await executor.ExecuteAsync(
                    "Експорт аналітичного JSON-звіту",
                    ct => reportingService.ExportAnalyticsReportToJsonAsync(validReportPath, simulatedBatchDelayMs: 60, ct));

                if (exportSuccessRes.IsSuccess)
                {
                    var loadedReportRes = await executor.ExecuteAsync(
                        "Асинхронне читання та верифікація JSON-звіту",
                        ct => reportingService.LoadReportFromJsonAsync(exportSuccessRes.Value, ct));

                    LibraryJsonReportDto dto = loadedReportRes.Value;
                    Console.WriteLine($"  [Звіт підтверджено]: Всього позицій = {dto.TotalItems}, доступно = {dto.AvailableItems}, видано = {dto.BorrowedItems}, читачів = {dto.TotalReaders}");
                }

                Console.WriteLine("\n=== 4. АСИНХРОННА ОПЕРАЦІЯ ЗІ СКАСУВАННЯМ ЧЕРЕЗ CANCELLATION TOKEN ===");
                using (CancellationTokenSource cts = new CancellationTokenSource())
                {
                    cts.CancelAfter(TimeSpan.FromMilliseconds(220));

                    var cancelledExportRes = await executor.ExecuteAsync(
                        "Тривалий експорт звіту з таймаутом 220 мс",
                        ct => reportingService.ExportAnalyticsReportToJsonAsync(cancelledReportPath, simulatedBatchDelayMs: 250, ct),
                        cts.Token);

                    Console.WriteLine($"  [Результат після скасування]: IsSuccess = {cancelledExportRes.IsSuccess}, Тип = {cancelledExportRes.ErrorType}");
                    Console.WriteLine($"  [Повідомлення]: {cancelledExportRes.ErrorMessage}");
                    Console.WriteLine($"  [Перевірка файлу]: Недописаний файл звіту створено = {File.Exists(cancelledReportPath)}");
                }

                Console.WriteLine("\n=== 5. ПІДСУМКОВИЙ ЖУРНАЛ ОПЕРАЦІЙ (АСИНХРОННИЙ ЛОГЕР) ===");
                IReadOnlyList<string> logs = await logger.ReadAllLogsAsync();
                Console.WriteLine($"Зафіксовано подій предметної області: {eventsCounter}");
                Console.WriteLine($"Записів у лог-файлі: {logs.Count}\n");
                foreach (string line in logs)
                {
                    Console.WriteLine($"  {line}");
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }
    }
}