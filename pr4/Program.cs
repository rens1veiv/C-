using System;
using System.Collections.Generic;
using System.Linq;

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
        ItemBorrowed,
        ItemReturned
    }

    public class LibraryEventArgs : EventArgs
    {
        public LibraryActionType ActionType { get; }
        public LibraryItem Item { get; }
        public Reader Reader { get; }
        public DateTime Timestamp { get; }

        public LibraryEventArgs(LibraryActionType actionType, LibraryItem item, Reader reader = null)
        {
            ActionType = actionType;
            Item = item;
            Reader = reader;
            Timestamp = DateTime.Now;
        }
    }

    public static class IdGenerator
    {
        public static Guid GenerateGuid()
        {
            return Guid.NewGuid();
        }

        public static string GenerateTicketNumber(int sequenceNumber)
        {
            Guard.AgainstNonPositive(sequenceNumber, nameof(sequenceNumber));
            return $"LIB-{DateTime.Now.Year}-{sequenceNumber:D4}";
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
        private Guid? _borrowedByReaderId;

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

        public Guid? BorrowedByReaderId => _borrowedByReaderId;

        protected LibraryItem(string title, int publicationYear)
        {
            Title = title;
            PublicationYear = publicationYear;
            IsAvailable = true;
            _borrowedByReaderId = null;
        }

        public void Borrow(Guid readerId)
        {
            if (!IsAvailable)
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже видано іншому читачу.");

            IsAvailable = false;
            _borrowedByReaderId = readerId;
        }

        public void Return()
        {
            if (IsAvailable)
                throw new LibraryOperationException(Id, $"Видання \"{Title}\" вже знаходиться у фонді бібліотеки.");

            IsAvailable = true;
            _borrowedByReaderId = null;
        }

        public virtual string GetInfo()
        {
            string status = IsAvailable ? "Доступно" : $"Видано (Читач: {_borrowedByReaderId.ToString().Substring(0, 8)})";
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
            set
            {
                Guard.AgainstNullOrWhiteSpace(value, nameof(TicketNumber));
                _ticketNumber = value;
            }
        }

        public Reader(string fullName, int ticketSequence)
        {
            FullName = fullName;
            TicketNumber = IdGenerator.GenerateTicketNumber(ticketSequence);
        }

        public string GetReaderInfo()
        {
            return $"Читач [{Id.ToString().Substring(0, 8)}]: {FullName}, Квиток: {TicketNumber}";
        }
    }

    public class Repository<T> where T : Entity
    {
        private readonly List<T> _storage = new List<T>();

        public int Count => _storage.Count;

        public void Add(T entity)
        {
            Guard.AgainstNull(entity, nameof(entity));

            if (_storage.Any(e => e.Id == entity.Id))
                throw new LibraryOperationException(entity.Id, $"Сутність із Id {entity.Id} вже зареєстрована у репозиторії.");

            _storage.Add(entity);
        }

        public T GetById(Guid id)
        {
            return _storage.FirstOrDefault(e => e.Id == id);
        }

        public Result<T> TryGetById(Guid id)
        {
            T entity = _storage.FirstOrDefault(e => e.Id == id);
            if (entity is null)
                return Result<T>.Failure($"Сутність із ідентифікатором {id} не знайдено.");

            return Result<T>.Success(entity);
        }

        public IReadOnlyList<T> GetAll()
        {
            return _storage.AsReadOnly();
        }

        public IEnumerable<T> Filter(Predicate<T> criteria)
        {
            Guard.AgainstNull(criteria, nameof(criteria));
            return _storage.Where(item => criteria(item));
        }

        public IEnumerable<T> SortBy<TKey>(Func<T, TKey> keySelector, bool descending = false)
        {
            Guard.AgainstNull(keySelector, nameof(keySelector));
            return descending ? _storage.OrderByDescending(keySelector) : _storage.OrderBy(keySelector);
        }

        public void ForEach(Action<T> action)
        {
            Guard.AgainstNull(action, nameof(action));
            foreach (T item in _storage)
            {
                action(item);
            }
        }

        public bool Remove(Guid id)
        {
            T entity = GetById(id);
            if (entity is null)
                return false;

            return _storage.Remove(entity);
        }
    }

    public class LibraryService
    {
        private readonly Repository<LibraryItem> _itemRepository;
        private readonly Repository<Reader> _readerRepository;

        public event EventHandler<LibraryEventArgs> LibraryStateChanged;

        public LibraryService(Repository<LibraryItem> itemRepository, Repository<Reader> readerRepository)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
        }

        public void RegisterItem(LibraryItem item)
        {
            _itemRepository.Add(item);
            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemAdded, item));
        }

        public Result<LibraryItem> TryBorrowItem(Guid itemId, Guid readerId)
        {
            Result<LibraryItem> itemResult = _itemRepository.TryGetById(itemId);
            if (!itemResult.IsSuccess)
                return Result<LibraryItem>.Failure($"Помилка видачі: {itemResult.ErrorMessage}");

            Result<Reader> readerResult = _readerRepository.TryGetById(readerId);
            if (!readerResult.IsSuccess)
                return Result<LibraryItem>.Failure($"Помилка видачі: {readerResult.ErrorMessage}");

            LibraryItem item = itemResult.Value;
            if (!item.IsAvailable)
                return Result<LibraryItem>.Failure($"Видання \"{item.Title}\" недоступне для видачі (вже на руках).");

            item.Borrow(readerId);
            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemBorrowed, item, readerResult.Value));
            return Result<LibraryItem>.Success(item);
        }

        public Result<LibraryItem> TryReturnItem(Guid itemId)
        {
            Result<LibraryItem> itemResult = _itemRepository.TryGetById(itemId);
            if (!itemResult.IsSuccess)
                return Result<LibraryItem>.Failure($"Помилка повернення: {itemResult.ErrorMessage}");

            LibraryItem item = itemResult.Value;
            if (item.IsAvailable)
                return Result<LibraryItem>.Failure($"Видання \"{item.Title}\" не було видано.");

            Reader previousReader = item.BorrowedByReaderId.HasValue
                ? _readerRepository.GetById(item.BorrowedByReaderId.Value)
                : null;

            item.Return();
            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemReturned, item, previousReader));
            return Result<LibraryItem>.Success(item);
        }

        protected virtual void OnLibraryStateChanged(LibraryEventArgs e)
        {
            LibraryStateChanged?.Invoke(this, e);
        }
    }

    public class AuditLoggerSubscriber
    {
        public void Subscribe(LibraryService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.LibraryStateChanged += HandleLibraryStateChanged;
        }

        public void Unsubscribe(LibraryService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.LibraryStateChanged -= HandleLibraryStateChanged;
        }

        private void HandleLibraryStateChanged(object sender, LibraryEventArgs e)
        {
            string readerPart = e.Reader != null ? $" | Читач: {e.Reader.FullName} ({e.Reader.TicketNumber})" : string.Empty;
            Console.WriteLine($"[LOG {e.Timestamp:HH:mm:ss}] Подія: {e.ActionType} | Видання: \"{e.Item.Title}\"{readerPart}");
        }
    }

    public class StatisticsTrackerSubscriber
    {
        public int TotalItemsAdded { get; private set; }
        public int TotalBorrows { get; private set; }
        public int TotalReturns { get; private set; }
        public int CurrentlyBorrowedCount => TotalBorrows - TotalReturns;

        public void Subscribe(LibraryService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.LibraryStateChanged += OnStateChanged;
        }

        private void OnStateChanged(object sender, LibraryEventArgs e)
        {
            switch (e.ActionType)
            {
                case LibraryActionType.ItemAdded:
                    TotalItemsAdded++;
                    break;
                case LibraryActionType.ItemBorrowed:
                    TotalBorrows++;
                    break;
                case LibraryActionType.ItemReturned:
                    TotalReturns++;
                    break;
            }
        }

        public void PrintSummary()
        {
            Console.WriteLine($"[СТАТИСТИКА] Додано видань: {TotalItemsAdded} | Всього видач: {TotalBorrows} | Повернень: {TotalReturns} | Зараз на руках: {CurrentlyBorrowedCount}");
        }
    }

    public class ReaderNotificationSubscriber
    {
        public void Subscribe(LibraryService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.LibraryStateChanged += SendNotification;
        }

        private void SendNotification(object sender, LibraryEventArgs e)
        {
            if (e.ActionType == LibraryActionType.ItemBorrowed && e.Reader != null)
            {
                Console.WriteLine($"[ПОВІДОМЛЕННЯ -> {e.Reader.FullName}]: Вам успішно видано \"{e.Item.Title}\". Термін повернення: 14 днів.");
            }
            else if (e.ActionType == LibraryActionType.ItemReturned && e.Reader != null)
            {
                Console.WriteLine($"[ПОВІДОМЛЕННЯ -> {e.Reader.FullName}]: Дякуємо за повернення \"{e.Item.Title}\"!");
            }
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            Repository<LibraryItem> itemRepository = new Repository<LibraryItem>();
            Repository<Reader> readerRepository = new Repository<Reader>();
            LibraryService libraryService = new LibraryService(itemRepository, readerRepository);

            AuditLoggerSubscriber logger = new AuditLoggerSubscriber();
            StatisticsTrackerSubscriber statistics = new StatisticsTrackerSubscriber();
            ReaderNotificationSubscriber notifier = new ReaderNotificationSubscriber();

            logger.Subscribe(libraryService);
            statistics.Subscribe(libraryService);
            notifier.Subscribe(libraryService);

            Console.WriteLine("=== 1. ПОДІЄВА МОДЕЛЬ: РЕЄСТРАЦІЯ ТА ОПЕРАЦІЇ З ВИДАННЯМИ ===");

            Reader reader1 = new Reader("Олександр Коваленко", 1);
            Reader reader2 = new Reader("Марія Бондаренко", 2);
            readerRepository.Add(reader1);
            readerRepository.Add(reader2);

            Book book1 = new Book("Чистий код", 2008, "Роберт Мартін", 464);
            Book book2 = new Book("Кобзар", 1840, "Тарас Шевченко", 720);
            Book book3 = new Book("Проєктування програмного забезпечення", 2021, "Мартін Фаулер", 380);
            Magazine mag1 = new Magazine("National Geographic", 2025, 11, "National Geographic Partners");

            libraryService.RegisterItem(book1);
            libraryService.RegisterItem(book2);
            libraryService.RegisterItem(book3);
            libraryService.RegisterItem(mag1);

            Console.WriteLine();
            libraryService.TryBorrowItem(book1.Id, reader1.Id);
            Console.WriteLine();
            libraryService.TryBorrowItem(mag1.Id, reader2.Id);
            Console.WriteLine();
            libraryService.TryReturnItem(book1.Id);

            Console.WriteLine("\n=== 2. ЗВЕДЕНА СТАТИСТИКА ПІДПИСНИКА ===");
            statistics.PrintSummary();

            Console.WriteLine("\n=== 3. ДЕЛЕГУВАННЯ ПОВЕДІНКИ (PREDICATE, FUNC, ACTION) ===");

            Predicate<LibraryItem> availableBooksAfter2000 = item =>
                item is Book && item.IsAvailable && item.PublicationYear > 2000;

            Console.WriteLine("Фільтрація (Predicate<LibraryItem>): доступні книги після 2000 року:");
            foreach (LibraryItem item in itemRepository.Filter(availableBooksAfter2000))
            {
                Console.WriteLine($" - {item.GetInfo()}");
            }

            Func<LibraryItem, int> sortByYearSelector = item => item.PublicationYear;

            Console.WriteLine("\nСортування (Func<LibraryItem, int>): за роком видання (за спаданням):");
            foreach (LibraryItem item in itemRepository.SortBy(sortByYearSelector, descending: true))
            {
                Console.WriteLine($" - {item.PublicationYear}: \"{item.Title}\"");
            }

            Console.WriteLine("\nОбробка колекції (Action<LibraryItem>): короткий звіт по всьому фонду:");
            Action<LibraryItem> printCompactReport = item =>
                Console.WriteLine($" * [{(item.IsAvailable ? "+" : "-")}] {item.Title}");

            itemRepository.ForEach(printCompactReport);
        }
    }
}