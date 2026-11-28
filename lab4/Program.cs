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

    public enum LibraryEventType
    {
        ItemCreated,
        ReaderRegistered,
        ItemStatusChanged,
        LoanIssued,
        LoanReturned,
        BusinessRuleViolated
    }

    public class LibraryDomainEventArgs : EventArgs
    {
        public Guid EventId { get; }
        public LibraryEventType EventType { get; }
        public string EntityType { get; }
        public Guid? EntityId { get; }
        public string Message { get; }
        public string Recipient { get; }
        public DateTime OccurredAt { get; }

        public LibraryDomainEventArgs(
            LibraryEventType eventType,
            string entityType,
            Guid? entityId,
            string message,
            string recipient = null)
        {
            EventId = Guid.NewGuid();
            EventType = eventType;
            EntityType = entityType;
            EntityId = entityId;
            Message = message;
            Recipient = recipient;
            OccurredAt = DateTime.Now;
        }
    }

    public class RuleViolationEventArgs : EventArgs
    {
        public string OperationName { get; }
        public string RuleDescription { get; }
        public Guid? TargetEntityId { get; }
        public DateTime OccurredAt { get; }

        public RuleViolationEventArgs(string operationName, string ruleDescription, Guid? targetEntityId = null)
        {
            OperationName = operationName;
            RuleDescription = ruleDescription;
            TargetEntityId = targetEntityId;
            OccurredAt = DateTime.Now;
        }
    }

    public interface ILibraryEventPublisher
    {
        event EventHandler<LibraryDomainEventArgs> DomainEventOccurred;
        event EventHandler<RuleViolationEventArgs> BusinessRuleViolated;
    }

    public interface ILibraryEventSubscriber
    {
        void Subscribe(ILibraryEventPublisher publisher);
        void Unsubscribe(ILibraryEventPublisher publisher);
    }

    public interface IRepository<T> : IEnumerable<T> where T : Entity
    {
        int Count { get; }
        void Add(T entity);
        T GetById(Guid id);
        Result<T> TryGetById(Guid id);
        bool Remove(Guid id);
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

    public class LibraryManagementService : ILibraryEventPublisher
    {
        private const int MaxActiveLoansPerReader = 2;

        private readonly IRepository<LibraryItem> _itemRepository;
        private readonly IRepository<Reader> _readerRepository;
        private readonly IRepository<LoanRecord> _loanRepository;

        public event EventHandler<LibraryDomainEventArgs> DomainEventOccurred;
        public event EventHandler<RuleViolationEventArgs> BusinessRuleViolated;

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

        public Result<Book> CreateBook(string title, int publicationYear, string author, int pageCount)
        {
            try
            {
                Book book = new Book(title.Trim(), publicationYear, author.Trim(), pageCount);

                bool duplicate = _itemRepository
                    .OfType<Book>()
                    .Any(b => b.Title.Equals(book.Title, StringComparison.OrdinalIgnoreCase) &&
                              b.Author.Equals(book.Author, StringComparison.OrdinalIgnoreCase));

                if (duplicate)
                {
                    string reason = $"Книга \"{book.Title}\" ({book.Author}) вже існує у каталозі.";
                    OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(CreateBook), reason));
                    return Result<Book>.Failure(reason);
                }

                _itemRepository.Add(book);
                OnDomainEventOccurred(new LibraryDomainEventArgs(
                    LibraryEventType.ItemCreated,
                    nameof(Book),
                    book.Id,
                    $"Створено книгу \"{book.Title}\" автора {book.Author}."));

                return Result<Book>.Success(book);
            }
            catch (DomainValidationException ex)
            {
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(CreateBook), ex.Message));
                return Result<Book>.Failure(ex.Message);
            }
        }

        public Result<Magazine> CreateMagazine(string title, int publicationYear, int issueNumber, string publisher)
        {
            try
            {
                Magazine magazine = new Magazine(title.Trim(), publicationYear, issueNumber, publisher.Trim());
                _itemRepository.Add(magazine);

                OnDomainEventOccurred(new LibraryDomainEventArgs(
                    LibraryEventType.ItemCreated,
                    nameof(Magazine),
                    magazine.Id,
                    $"Створено журнал \"{magazine.Title}\" №{magazine.IssueNumber}."));

                return Result<Magazine>.Success(magazine);
            }
            catch (DomainValidationException ex)
            {
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(CreateMagazine), ex.Message));
                return Result<Magazine>.Failure(ex.Message);
            }
        }

        public Result<Reader> RegisterReader(string fullName)
        {
            try
            {
                Reader reader = new Reader(fullName.Trim());
                _readerRepository.Add(reader);

                OnDomainEventOccurred(new LibraryDomainEventArgs(
                    LibraryEventType.ReaderRegistered,
                    nameof(Reader),
                    reader.Id,
                    $"Зареєстровано нового читача: {reader.FullName} (квиток {reader.TicketNumber}).",
                    reader.FullName));

                return Result<Reader>.Success(reader);
            }
            catch (DomainValidationException ex)
            {
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(RegisterReader), ex.Message));
                return Result<Reader>.Failure(ex.Message);
            }
        }

        public Result<LoanRecord> IssueItemToReader(Guid itemId, Guid readerId, int loanDays = 14)
        {
            Result<LibraryItem> itemRes = _itemRepository.TryGetById(itemId);
            if (!itemRes.IsSuccess)
            {
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(IssueItemToReader), itemRes.ErrorMessage, itemId));
                return Result<LoanRecord>.Failure(itemRes.ErrorMessage);
            }

            Result<Reader> readerRes = _readerRepository.TryGetById(readerId);
            if (!readerRes.IsSuccess)
            {
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(IssueItemToReader), readerRes.ErrorMessage, readerId));
                return Result<LoanRecord>.Failure(readerRes.ErrorMessage);
            }

            LibraryItem item = itemRes.Value;
            Reader reader = readerRes.Value;

            if (!reader.IsActive)
            {
                string reason = $"Читач {reader.FullName} має заблокований обліковий запис.";
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(IssueItemToReader), reason, reader.Id));
                return Result<LoanRecord>.Failure(reason);
            }

            if (!item.IsAvailable)
            {
                string reason = $"Видання \"{item.Title}\" недоступне (вже перебуває на руках).";
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(IssueItemToReader), reason, item.Id));
                return Result<LoanRecord>.Failure(reason);
            }

            int activeLoansCount = _loanRepository.Count(l => l.ReaderId == readerId && !l.IsClosed);
            if (activeLoansCount >= MaxActiveLoansPerReader)
            {
                string reason = $"Читач {reader.FullName} досяг ліміту активних видач ({MaxActiveLoansPerReader}).";
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(IssueItemToReader), reason, reader.Id));
                return Result<LoanRecord>.Failure(reason);
            }

            LoanRecord loan = new LoanRecord(item.Id, reader.Id, loanDays);
            item.MarkAsBorrowed();
            _loanRepository.Add(loan);

            OnDomainEventOccurred(new LibraryDomainEventArgs(
                LibraryEventType.ItemStatusChanged,
                nameof(LibraryItem),
                item.Id,
                $"Статус видання \"{item.Title}\" змінено: Доступно -> Видано."));

            OnDomainEventOccurred(new LibraryDomainEventArgs(
                LibraryEventType.LoanIssued,
                nameof(LoanRecord),
                loan.Id,
                $"Видання \"{item.Title}\" видано читачу {reader.FullName} до {loan.DueDate:dd.MM.yyyy}.",
                reader.FullName));

            return Result<LoanRecord>.Success(loan);
        }

        public Result<LoanRecord> ReturnItemByLoanId(Guid loanId)
        {
            Result<LoanRecord> loanRes = _loanRepository.TryGetById(loanId);
            if (!loanRes.IsSuccess)
            {
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(ReturnItemByLoanId), loanRes.ErrorMessage, loanId));
                return Result<LoanRecord>.Failure(loanRes.ErrorMessage);
            }

            LoanRecord loan = loanRes.Value;
            if (loan.IsClosed)
            {
                string reason = "Спроба повторно закрити вже завершену видачу.";
                OnBusinessRuleViolated(new RuleViolationEventArgs(nameof(ReturnItemByLoanId), reason, loan.Id));
                return Result<LoanRecord>.Failure(reason);
            }

            LibraryItem item = _itemRepository.GetById(loan.ItemId);
            Reader reader = _readerRepository.GetById(loan.ReaderId);

            loan.Close();
            item.MarkAsReturned();

            OnDomainEventOccurred(new LibraryDomainEventArgs(
                LibraryEventType.ItemStatusChanged,
                nameof(LibraryItem),
                item.Id,
                $"Статус видання \"{item.Title}\" змінено: Видано -> Доступно."));

            OnDomainEventOccurred(new LibraryDomainEventArgs(
                LibraryEventType.LoanReturned,
                nameof(LoanRecord),
                loan.Id,
                $"Видання \"{item.Title}\" успішно повернуто читачем {reader?.FullName ?? "Невідомий"}.",
                reader?.FullName));

            return Result<LoanRecord>.Success(loan);
        }

        protected virtual void OnDomainEventOccurred(LibraryDomainEventArgs e)
        {
            DomainEventOccurred?.Invoke(this, e);
        }

        protected virtual void OnBusinessRuleViolated(RuleViolationEventArgs e)
        {
            BusinessRuleViolated?.Invoke(this, e);
        }
    }

    public class UserNotificationSubscriber : ILibraryEventSubscriber
    {
        public void Subscribe(ILibraryEventPublisher publisher)
        {
            Guard.AgainstNull(publisher, nameof(publisher));
            publisher.DomainEventOccurred += OnDomainEvent;
            publisher.BusinessRuleViolated += OnRuleViolated;
        }

        public void Unsubscribe(ILibraryEventPublisher publisher)
        {
            Guard.AgainstNull(publisher, nameof(publisher));
            publisher.DomainEventOccurred -= OnDomainEvent;
            publisher.BusinessRuleViolated -= OnRuleViolated;
        }

        private void OnDomainEvent(object sender, LibraryDomainEventArgs e)
        {
            switch (e.EventType)
            {
                case LibraryEventType.ReaderRegistered:
                    Console.WriteLine($"  [Сповіщення користувачу -> {e.Recipient}]: Вітаємо у бібліотеці! {e.Message}");
                    break;
                case LibraryEventType.LoanIssued:
                    Console.WriteLine($"  [Сповіщення користувачу -> {e.Recipient}]: Квитанція оформлена. {e.Message}");
                    break;
                case LibraryEventType.LoanReturned:
                    Console.WriteLine($"  [Сповіщення користувачу -> {e.Recipient}]: Дякуємо за вчасне повернення! {e.Message}");
                    break;
            }
        }

        private void OnRuleViolated(object sender, RuleViolationEventArgs e)
        {
            Console.WriteLine($"  [Попередження оператору]: Операцію '{e.OperationName}' відхилено — {e.RuleDescription}");
        }
    }

    public class FileEventLoggerSubscriber : ILibraryEventSubscriber
    {
        private readonly string _logPath;

        public string LogPath => _logPath;

        public FileEventLoggerSubscriber(string logPath)
        {
            Guard.AgainstNullOrWhiteSpace(logPath, nameof(logPath));
            _logPath = Path.GetFullPath(logPath);
        }

        public void Subscribe(ILibraryEventPublisher publisher)
        {
            Guard.AgainstNull(publisher, nameof(publisher));
            publisher.DomainEventOccurred += OnDomainEvent;
            publisher.BusinessRuleViolated += OnRuleViolated;
        }

        public void Unsubscribe(ILibraryEventPublisher publisher)
        {
            Guard.AgainstNull(publisher, nameof(publisher));
            publisher.DomainEventOccurred -= OnDomainEvent;
            publisher.BusinessRuleViolated -= OnRuleViolated;
        }

        private void OnDomainEvent(object sender, LibraryDomainEventArgs e)
        {
            string line = $"[{e.OccurredAt:HH:mm:ss.fff}] [EVENT:{e.EventType}] [{e.EntityType}] {e.Message}";
            File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8);
        }

        private void OnRuleViolated(object sender, RuleViolationEventArgs e)
        {
            string line = $"[{e.OccurredAt:HH:mm:ss.fff}] [RULE_VIOLATION] [{e.OperationName}] {e.RuleDescription}";
            File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8);
        }

        public IReadOnlyList<string> GetLoggedLines()
        {
            return File.Exists(_logPath) ? File.ReadAllLines(_logPath, Encoding.UTF8) : Array.Empty<string>();
        }
    }

    public class DomainStatisticsSubscriber : ILibraryEventSubscriber
    {
        private readonly Dictionary<LibraryEventType, int> _eventCounters = new Dictionary<LibraryEventType, int>();
        private int _ruleViolationsCount;

        public int TotalDomainEvents => _eventCounters.Values.Sum();
        public int RuleViolationsCount => _ruleViolationsCount;

        public void Subscribe(ILibraryEventPublisher publisher)
        {
            Guard.AgainstNull(publisher, nameof(publisher));
            publisher.DomainEventOccurred += OnDomainEvent;
            publisher.BusinessRuleViolated += OnRuleViolated;
        }

        public void Unsubscribe(ILibraryEventPublisher publisher)
        {
            Guard.AgainstNull(publisher, nameof(publisher));
            publisher.DomainEventOccurred -= OnDomainEvent;
            publisher.BusinessRuleViolated -= OnRuleViolated;
        }

        private void OnDomainEvent(object sender, LibraryDomainEventArgs e)
        {
            if (!_eventCounters.ContainsKey(e.EventType))
                _eventCounters[e.EventType] = 0;

            _eventCounters[e.EventType]++;
        }

        private void OnRuleViolated(object sender, RuleViolationEventArgs e)
        {
            _ruleViolationsCount++;
        }

        public void PrintSummary()
        {
            Console.WriteLine($"Загальна кількість доменних подій: {TotalDomainEvents}");
            foreach (var pair in _eventCounters.OrderBy(p => p.Key.ToString()))
            {
                Console.WriteLine($" - {pair.Key}: {pair.Value}");
            }
            Console.WriteLine($"Зафіксовано порушень бізнес-правил: {RuleViolationsCount}");
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            string eventLogPath = Path.Combine(Path.GetTempPath(), $"library_events_{Guid.NewGuid():N}.log");

            IRepository<LibraryItem> itemRepository = new DomainCollection<LibraryItem>();
            IRepository<Reader> readerRepository = new DomainCollection<Reader>();
            IRepository<LoanRecord> loanRepository = new DomainCollection<LoanRecord>();

            LibraryManagementService libraryService = new LibraryManagementService(
                itemRepository,
                readerRepository,
                loanRepository);

            UserNotificationSubscriber notificationSubscriber = new UserNotificationSubscriber();
            FileEventLoggerSubscriber fileLoggerSubscriber = new FileEventLoggerSubscriber(eventLogPath);
            DomainStatisticsSubscriber statisticsSubscriber = new DomainStatisticsSubscriber();

            notificationSubscriber.Subscribe(libraryService);
            fileLoggerSubscriber.Subscribe(libraryService);
            statisticsSubscriber.Subscribe(libraryService);

            try
            {
                Console.WriteLine("=== 1. СТВОРЕННЯ СУТНОСТЕЙ ТА РЕЄСТРАЦІЯ ЧИТАЧІВ ===");
                var book1 = libraryService.CreateBook("Чистий код", 2008, "Роберт Мартін", 464);
                var book2 = libraryService.CreateBook("Архітектура програмних систем", 2021, "Роберт Мартін", 432);
                var mag1 = libraryService.CreateMagazine("IEEE Software", 2026, 2, "IEEE Computer Society");

                var reader1 = libraryService.RegisterReader("Олександр Коваленко");
                var reader2 = libraryService.RegisterReader("Марія Бондаренко");

                Console.WriteLine("\n=== 2. ОФОРМЛЕННЯ ВИДАЧІ ТА ЗМІНА СТАТУСУ ВИДАНЬ ===");
                var loan1 = libraryService.IssueItemToReader(book1.Value.Id, reader1.Value.Id, 14);
                var loan2 = libraryService.IssueItemToReader(mag1.Value.Id, reader1.Value.Id, 7);

                Console.WriteLine("\n=== 3. МОДЕЛЮВАННЯ ПОРУШЕННЯ БІЗНЕС-ПРАВИЛ ===");
                libraryService.CreateBook("Чистий код", 2008, "Роберт Мартін", 464);
                libraryService.IssueItemToReader(book1.Value.Id, reader2.Value.Id, 14);
                libraryService.IssueItemToReader(book2.Value.Id, reader1.Value.Id, 14);

                Console.WriteLine("\n=== 4. ПОВЕРНЕННЯ ВИДАННЯ ДО ФОНДУ ===");
                libraryService.ReturnItemByLoanId(loan1.Value.Id);

                Console.WriteLine("\n=== 5. ПІДСУМКОВА СТАТИСТИКА ПІДПИСНИКА АНАЛІТИКИ ===");
                statisticsSubscriber.PrintSummary();

                Console.WriteLine("\n=== 6. ЖУРНАЛ ПОДІЙ ІЗ ЛОГ-ФАЙЛУ ===");
                foreach (string logLine in fileLoggerSubscriber.GetLoggedLines())
                {
                    Console.WriteLine(logLine);
                }
            }
            finally
            {
                notificationSubscriber.Unsubscribe(libraryService);
                fileLoggerSubscriber.Unsubscribe(libraryService);
                statisticsSubscriber.Unsubscribe(libraryService);

                if (File.Exists(eventLogPath))
                {
                    File.Delete(eventLogPath);
                }
            }
        }
    }
}