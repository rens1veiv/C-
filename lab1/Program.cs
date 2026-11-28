using System;
using System.Collections;
using System.Collections.Generic;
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

    public class Result<T>
    {
        public bool IsSuccess { get; }
        public T Value { get; }
        public string ErrorMessage { get; }

        private Result(bool isSuccess, T value, string errorMessage)
        {
            IsSuccess = isSuccess;
            Value = value;
            ErrorMessage = errorMessage;
        }

        public static Result<T> Success(T value)
        {
            return new Result<T>(true, value, null);
        }

        public static Result<T> Failure(string errorMessage)
        {
            return new Result<T>(false, default, errorMessage);
        }
    }

    public enum LibraryActionType
    {
        ItemAdded,
        ItemUpdated,
        ItemRemoved,
        ReaderRegistered,
        LoanCreated,
        LoanClosed
    }

    public class LibraryEventArgs : EventArgs
    {
        public LibraryActionType ActionType { get; }
        public string Description { get; }
        public DateTime Timestamp { get; }

        public LibraryEventArgs(LibraryActionType actionType, string description)
        {
            ActionType = actionType;
            Description = description;
            Timestamp = DateTime.Now;
        }
    }

    public interface IRepository<T> : IEnumerable<T> where T : Entity
    {
        int Count { get; }
        void Add(T entity);
        T GetById(Guid id);
        Result<T> TryGetById(Guid id);
        IEnumerable<T> Filter(Predicate<T> criteria);
        IEnumerable<T> SortBy<TKey>(Func<T, TKey> keySelector, bool descending = false);
        void ForEach(Action<T> action);
        bool Remove(Guid id);
    }

    public interface INotificationService
    {
        void Notify(string recipient, string message);
    }

    public interface ILibraryEventSubscriber
    {
        void Subscribe(LibraryManagementService service);
        void Unsubscribe(LibraryManagementService service);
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
                throw new DomainValidationException(paramName, $"Поле '{paramName}' має бути в межах від {min} до {max}.");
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
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже видано.");

            IsAvailable = false;
        }

        public void MarkAsReturned()
        {
            if (IsAvailable)
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже знаходиться у фонді.");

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

    public class Magazine : LibraryItem
    {
        private int _issueNumber;
        private string _publisher;

        public int IssueNumber
        {
            get => _issueNumber;
            set
            {
                Guard.AgainstNonPositive(value, nameof(IssueNumber));
                _issueNumber = value;
            }
        }

        public string Publisher
        {
            get => _publisher;
            set
            {
                Guard.AgainstNullOrWhiteSpace(value, nameof(Publisher));
                _publisher = value;
            }
        }

        public Magazine(string title, int publicationYear, int issueNumber, string publisher)
            : base(title, publicationYear)
        {
            IssueNumber = issueNumber;
            Publisher = publisher;
        }

        public override string GetInfo()
        {
            return $"{base.GetInfo()} | Журнал | Випуск №{IssueNumber}, Видавництво: {Publisher}";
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
            private set
            {
                Guard.AgainstNullOrWhiteSpace(value, nameof(TicketNumber));
                _ticketNumber = value;
            }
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
            ReturnedAt = null;
        }

        public void Close()
        {
            if (IsClosed)
                throw new LibraryOperationException(Id, "Запис видачі вже закрито.");

            ReturnedAt = DateTime.Now;
        }

        public string GetLoanInfo(string itemTitle, string readerName)
        {
            string status = IsClosed
                ? $"Повернено: {ReturnedAt:dd.MM.yyyy HH:mm}"
                : $"Активна (повернути до {DueDate:dd.MM.yyyy})";

            return $"[{Id.ToString().Substring(0, 8)}] Видання: \"{itemTitle}\" -> Читач: {readerName} | {status}";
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
                    throw new LibraryOperationException(entity.Id, $"Сутність із Id {entity.Id} вже існує.");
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

        public IEnumerable<T> Filter(Predicate<T> criteria)
        {
            Guard.AgainstNull(criteria, nameof(criteria));
            for (int i = 0; i < _count; i++)
            {
                if (criteria(_items[i]))
                    yield return _items[i];
            }
        }

        public IEnumerable<T> SortBy<TKey>(Func<T, TKey> keySelector, bool descending = false)
        {
            Guard.AgainstNull(keySelector, nameof(keySelector));
            return descending ? this.OrderByDescending(keySelector) : this.OrderBy(keySelector);
        }

        public void ForEach(Action<T> action)
        {
            Guard.AgainstNull(action, nameof(action));
            for (int i = 0; i < _count; i++)
            {
                action(_items[i]);
            }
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

    public class ConsoleNotificationService : INotificationService
    {
        public void Notify(string recipient, string message)
        {
            Console.WriteLine($"  [Сповіщення -> {recipient}]: {message}");
        }
    }

    public class LibraryManagementService
    {
        private const int MaxActiveLoansPerReader = 2;
        private const int DefaultLoanDurationDays = 14;

        private readonly IRepository<LibraryItem> _itemRepository;
        private readonly IRepository<Reader> _readerRepository;
        private readonly IRepository<LoanRecord> _loanRepository;
        private readonly INotificationService _notificationService;

        public event EventHandler<LibraryEventArgs> StateChanged;

        public LibraryManagementService(
            IRepository<LibraryItem> itemRepository,
            IRepository<Reader> readerRepository,
            IRepository<LoanRecord> loanRepository,
            INotificationService notificationService)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));
            Guard.AgainstNull(loanRepository, nameof(loanRepository));
            Guard.AgainstNull(notificationService, nameof(notificationService));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
            _loanRepository = loanRepository;
            _notificationService = notificationService;
        }

        public Result<Book> CreateBook(string title, int publicationYear, string author, int pageCount)
        {
            try
            {
                bool duplicateExists = _itemRepository
                    .OfType<Book>()
                    .Any(b => b.Title.Equals(title.Trim(), StringComparison.OrdinalIgnoreCase) &&
                              b.Author.Equals(author.Trim(), StringComparison.OrdinalIgnoreCase));

                if (duplicateExists)
                    return Result<Book>.Failure($"Книга \"{title}\" автора {author} вже існує в каталозі.");

                Book book = new Book(title.Trim(), publicationYear, author.Trim(), pageCount);
                _itemRepository.Add(book);
                RaiseStateChanged(LibraryActionType.ItemAdded, $"Додано книгу \"{book.Title}\" ({book.Author}).");
                return Result<Book>.Success(book);
            }
            catch (DomainValidationException ex)
            {
                return Result<Book>.Failure(ex.Message);
            }
        }

        public Result<Magazine> CreateMagazine(string title, int publicationYear, int issueNumber, string publisher)
        {
            try
            {
                bool duplicateExists = _itemRepository
                    .OfType<Magazine>()
                    .Any(m => m.Title.Equals(title.Trim(), StringComparison.OrdinalIgnoreCase) &&
                              m.PublicationYear == publicationYear &&
                              m.IssueNumber == issueNumber);

                if (duplicateExists)
                    return Result<Magazine>.Failure($"Журнал \"{title}\" №{issueNumber} ({publicationYear}) вже зареєстровано.");

                Magazine magazine = new Magazine(title.Trim(), publicationYear, issueNumber, publisher.Trim());
                _itemRepository.Add(magazine);
                RaiseStateChanged(LibraryActionType.ItemAdded, $"Додано журнал \"{magazine.Title}\" №{magazine.IssueNumber}.");
                return Result<Magazine>.Success(magazine);
            }
            catch (DomainValidationException ex)
            {
                return Result<Magazine>.Failure(ex.Message);
            }
        }

        public Result<Reader> RegisterReader(string fullName)
        {
            try
            {
                bool exists = _readerRepository
                    .Any(r => r.FullName.Equals(fullName.Trim(), StringComparison.OrdinalIgnoreCase));

                if (exists)
                    return Result<Reader>.Failure($"Читач \"{fullName}\" вже зареєстрований у системі.");

                Reader reader = new Reader(fullName.Trim());
                _readerRepository.Add(reader);
                RaiseStateChanged(LibraryActionType.ReaderRegistered, $"Зареєстровано читача {reader.FullName} ({reader.TicketNumber}).");
                return Result<Reader>.Success(reader);
            }
            catch (DomainValidationException ex)
            {
                return Result<Reader>.Failure(ex.Message);
            }
        }

        public Result<LibraryItem> GetItemById(Guid itemId)
        {
            return _itemRepository.TryGetById(itemId);
        }

        public IReadOnlyList<LibraryItem> SearchItemsByTitle(string titleFragment)
        {
            if (string.IsNullOrWhiteSpace(titleFragment))
                return Array.Empty<LibraryItem>();

            return _itemRepository
                .Where(item => item.Title.Contains(titleFragment.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.Title)
                .ToList();
        }

        public Result<Reader> FindReaderByTicket(string ticketNumber)
        {
            if (string.IsNullOrWhiteSpace(ticketNumber))
                return Result<Reader>.Failure("Номер квитка не може бути порожнім.");

            Reader reader = _readerRepository
                .FirstOrDefault(r => r.TicketNumber.Equals(ticketNumber.Trim(), StringComparison.OrdinalIgnoreCase));

            if (reader is null)
                return Result<Reader>.Failure($"Читача з квитком '{ticketNumber}' не знайдено.");

            return Result<Reader>.Success(reader);
        }

        public Result<LibraryItem> UpdateItemDetails(Guid itemId, string newTitle, int newPublicationYear)
        {
            Result<LibraryItem> itemResult = _itemRepository.TryGetById(itemId);
            if (!itemResult.IsSuccess)
                return Result<LibraryItem>.Failure(itemResult.ErrorMessage);

            LibraryItem item = itemResult.Value;

            if (!item.IsAvailable)
                return Result<LibraryItem>.Failure($"Неможливо редагувати видання \"{item.Title}\", поки воно знаходиться у читача.");

            try
            {
                string oldTitle = item.Title;
                item.Title = newTitle.Trim();
                item.PublicationYear = newPublicationYear;

                RaiseStateChanged(LibraryActionType.ItemUpdated, $"Оновлено видання: \"{oldTitle}\" -> \"{item.Title}\" ({item.PublicationYear}).");
                return Result<LibraryItem>.Success(item);
            }
            catch (DomainValidationException ex)
            {
                return Result<LibraryItem>.Failure(ex.Message);
            }
        }

        public Result<bool> DeleteItem(Guid itemId)
        {
            Result<LibraryItem> itemResult = _itemRepository.TryGetById(itemId);
            if (!itemResult.IsSuccess)
                return Result<bool>.Failure(itemResult.ErrorMessage);

            LibraryItem item = itemResult.Value;

            if (!item.IsAvailable)
                return Result<bool>.Failure($"Заборонено видаляти видання \"{item.Title}\", оскільки воно видане читачу.");

            bool hasHistory = _loanRepository.Any(l => l.ItemId == itemId);
            if (hasHistory)
                return Result<bool>.Failure($"Заборонено видаляти видання \"{item.Title}\", оскільки воно фігурує в історії видач.");

            bool removed = _itemRepository.Remove(itemId);
            if (removed)
            {
                RaiseStateChanged(LibraryActionType.ItemRemoved, $"Видалено видання \"{item.Title}\" з каталогу.");
            }

            return Result<bool>.Success(removed);
        }

        public Result<LoanRecord> IssueItemToReader(Guid itemId, Guid readerId, int loanDays = DefaultLoanDurationDays)
        {
            Result<LibraryItem> itemResult = _itemRepository.TryGetById(itemId);
            if (!itemResult.IsSuccess)
                return Result<LoanRecord>.Failure($"Помилка оформлення: {itemResult.ErrorMessage}");

            Result<Reader> readerResult = _readerRepository.TryGetById(readerId);
            if (!readerResult.IsSuccess)
                return Result<LoanRecord>.Failure($"Помилка оформлення: {readerResult.ErrorMessage}");

            LibraryItem item = itemResult.Value;
            Reader reader = readerResult.Value;

            if (!reader.IsActive)
                return Result<LoanRecord>.Failure($"Читач {reader.FullName} має заблокований квиток і не може брати видання.");

            if (!item.IsAvailable)
                return Result<LoanRecord>.Failure($"Видання \"{item.Title}\" вже видано іншому читачу.");

            int activeReaderLoans = _loanRepository.Count(l => l.ReaderId == readerId && !l.IsClosed);
            if (activeReaderLoans >= MaxActiveLoansPerReader)
                return Result<LoanRecord>.Failure($"Перевищено ліміт видач для читача {reader.FullName} (максимум {MaxActiveLoansPerReader} активні видачі).");

            try
            {
                LoanRecord loan = new LoanRecord(item.Id, reader.Id, loanDays);
                item.MarkAsBorrowed();
                _loanRepository.Add(loan);

                _notificationService.Notify(
                    reader.FullName,
                    $"Оформлено видачу \"{item.Title}\". Повернути до {loan.DueDate:dd.MM.yyyy}.");

                RaiseStateChanged(
                    LibraryActionType.LoanCreated,
                    $"Видано \"{item.Title}\" читачу {reader.FullName} (Запис #{loan.Id.ToString().Substring(0, 8)}).");

                return Result<LoanRecord>.Success(loan);
            }
            catch (Exception ex) when (ex is DomainValidationException || ex is LibraryOperationException)
            {
                return Result<LoanRecord>.Failure(ex.Message);
            }
        }

        public Result<LoanRecord> ReturnItemByLoanId(Guid loanId)
        {
            Result<LoanRecord> loanResult = _loanRepository.TryGetById(loanId);
            if (!loanResult.IsSuccess)
                return Result<LoanRecord>.Failure(loanResult.ErrorMessage);

            LoanRecord loan = loanResult.Value;
            if (loan.IsClosed)
                return Result<LoanRecord>.Failure("Цей запис видачі вже закрито раніше.");

            LibraryItem item = _itemRepository.GetById(loan.ItemId);
            Reader reader = _readerRepository.GetById(loan.ReaderId);

            if (item is null)
                return Result<LoanRecord>.Failure("Пов'язане видання не знайдено в каталозі.");

            loan.Close();
            item.MarkAsReturned();

            if (reader != null)
            {
                _notificationService.Notify(reader.FullName, $"Повернення \"{item.Title}\" підтверджено.");
            }

            RaiseStateChanged(
                LibraryActionType.LoanClosed,
                $"Повернено \"{item.Title}\" від читача {reader?.FullName ?? "Невідомий"}.");

            return Result<LoanRecord>.Success(loan);
        }

        public IReadOnlyList<LibraryItem> GetAllItems()
        {
            return _itemRepository.OrderBy(i => i.Title).ToList();
        }

        public IReadOnlyList<Reader> GetAllReaders()
        {
            return _readerRepository.OrderBy(r => r.TicketNumber).ToList();
        }

        public IReadOnlyList<string> GetFormattedLoansReport()
        {
            return _loanRepository
                .Select(loan =>
                {
                    LibraryItem item = _itemRepository.GetById(loan.ItemId);
                    Reader reader = _readerRepository.GetById(loan.ReaderId);
                    return loan.GetLoanInfo(item?.Title ?? "Видалено", reader?.FullName ?? "Невідомий");
                })
                .ToList();
        }

        private void RaiseStateChanged(LibraryActionType actionType, string description)
        {
            StateChanged?.Invoke(this, new LibraryEventArgs(actionType, description));
        }
    }

    public class ConsoleAuditSubscriber : ILibraryEventSubscriber
    {
        public void Subscribe(LibraryManagementService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.StateChanged += OnStateChanged;
        }

        public void Unsubscribe(LibraryManagementService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.StateChanged -= OnStateChanged;
        }

        private void OnStateChanged(object sender, LibraryEventArgs e)
        {
            Console.WriteLine($"  [АУДИТ {e.Timestamp:HH:mm:ss}] [{e.ActionType}] {e.Description}");
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            IRepository<LibraryItem> itemRepository = new DomainCollection<LibraryItem>();
            IRepository<Reader> readerRepository = new DomainCollection<Reader>();
            IRepository<LoanRecord> loanRepository = new DomainCollection<LoanRecord>();
            INotificationService notificationService = new ConsoleNotificationService();

            LibraryManagementService libraryService = new LibraryManagementService(
                itemRepository,
                readerRepository,
                loanRepository,
                notificationService);

            ConsoleAuditSubscriber auditSubscriber = new ConsoleAuditSubscriber();
            auditSubscriber.Subscribe(libraryService);

            Console.WriteLine("=== 1. СТВОРЕННЯ СУТНОСТЕЙ ЧЕРЕЗ СЕРВІС ===");
            var book1Res = libraryService.CreateBook("Чистий код", 2008, "Роберт Мартін", 464);
            var book2Res = libraryService.CreateBook("Рефакторинг", 2018, "Мартін Фаулер", 448);
            var book3Res = libraryService.CreateBook("Кобзар", 1840, "Тарас Шевченко", 720);
            var mag1Res = libraryService.CreateMagazine("National Geographic", 2025, 11, "National Geographic Partners");
            var tempBookRes = libraryService.CreateBook("Тимчасовий довідник", 2022, "Невідомий", 120);

            var duplicateBookRes = libraryService.CreateBook("Чистий код", 2008, "Роберт Мартін", 464);
            PrintFailureIfAny("Спроба створити дублікат книги", duplicateBookRes);

            var reader1Res = libraryService.RegisterReader("Олександр Коваленко");
            var reader2Res = libraryService.RegisterReader("Марія Бондаренко");

            Console.WriteLine("\n=== 2. ПОШУК ТА ОНОВЛЕННЯ СУТНОСТЕЙ ===");
            var foundReader = libraryService.FindReaderByTicket(reader1Res.Value.TicketNumber);
            if (foundReader.IsSuccess)
                Console.WriteLine($"Знайдено читача за квитком: {foundReader.Value.GetReaderInfo()}");

            var foundItems = libraryService.SearchItemsByTitle("код");
            Console.WriteLine($"Пошук видань за фрагментом 'код': знайдено {foundItems.Count}");
            foreach (var item in foundItems)
                Console.WriteLine($" - {item.GetInfo()}");

            var updateRes = libraryService.UpdateItemDetails(
                tempBookRes.Value.Id,
                "Довідник розробника C#",
                2024);
            if (updateRes.IsSuccess)
                Console.WriteLine($"Оновлений запис: {updateRes.Value.GetInfo()}");

            Console.WriteLine("\n=== 3. СЦЕНАРІЙ ВЗАЄМОДІЇ ТРЬОХ СУТНОСТЕЙ (ВИДАННЯ + ЧИТАЧ + ЗАПИС ВИДАЧІ) ===");
            var loan1Res = libraryService.IssueItemToReader(book1Res.Value.Id, reader1Res.Value.Id, 14);
            var loan2Res = libraryService.IssueItemToReader(mag1Res.Value.Id, reader1Res.Value.Id, 7);

            var loanLimitRes = libraryService.IssueItemToReader(book2Res.Value.Id, reader1Res.Value.Id, 14);
            PrintFailureIfAny("Перевірка ліміту активних видач на одного читача", loanLimitRes);

            var loanAlreadyBorrowedRes = libraryService.IssueItemToReader(book1Res.Value.Id, reader2Res.Value.Id, 14);
            PrintFailureIfAny("Спроба видати вже зайняту книгу іншому читачу", loanAlreadyBorrowedRes);

            Console.WriteLine("\n=== 4. ПЕРЕВІРКА ОБМЕЖЕНЬ ПРИ ВИДАЛЕННІ ТА ПОВЕРНЕННЯ ВИДАННЯ ===");
            var deleteBorrowedRes = libraryService.DeleteItem(book1Res.Value.Id);
            PrintFailureIfAny("Спроба видалити книгу, яка зараз на руках", deleteBorrowedRes);

            var deleteUnusedRes = libraryService.DeleteItem(tempBookRes.Value.Id);
            if (deleteUnusedRes.IsSuccess)
                Console.WriteLine("Видання без історії видач успішно видалено.");

            var returnRes = libraryService.ReturnItemByLoanId(loan1Res.Value.Id);
            if (returnRes.IsSuccess)
                Console.WriteLine("Книгу успішно повернуто до фонду.");

            var loanAfterReturnRes = libraryService.IssueItemToReader(book1Res.Value.Id, reader2Res.Value.Id, 21);
            if (loanAfterReturnRes.IsSuccess)
                Console.WriteLine("Повернуту книгу успішно видано іншому читачу.");

            Console.WriteLine("\n=== 5. ПІДСУМКОВИЙ СТАН СИСТЕМИ ===");
            Console.WriteLine("Каталог видань:");
            foreach (var item in libraryService.GetAllItems())
                Console.WriteLine($" - {item.GetInfo()}");

            Console.WriteLine("\nЗареєстровані читачі:");
            foreach (var reader in libraryService.GetAllReaders())
                Console.WriteLine($" - {reader.GetReaderInfo()}");

            Console.WriteLine("\nЖурнал видач (зв'язки між сутностями):");
            foreach (var reportLine in libraryService.GetFormattedLoansReport())
                Console.WriteLine($" - {reportLine}");
        }

        static void PrintFailureIfAny<T>(string scenarioTitle, Result<T> result)
        {
            if (!result.IsSuccess)
                Console.WriteLine($"  [Бізнес-обмеження спрацювало] {scenarioTitle}: {result.ErrorMessage}");
        }
    }
}