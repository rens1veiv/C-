using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        void Subscribe(LibraryService service);
        void Unsubscribe(LibraryService service);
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
            int next = Interlocked.Increment(ref _ticketCounter);
            return $"LIB-{DateTime.Now.Year}-{next:D4}";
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

        public Reader(string fullName)
        {
            FullName = fullName;
            TicketNumber = IdGenerator.GenerateNextTicketNumber();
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

            int targetIndex = _count;
            Thread.SpinWait(50);
            _items[targetIndex] = entity;
            _count = targetIndex + 1;
        }

        public T GetById(Guid id)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_items[i] != null && _items[i].Id == id)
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
                if (_items[i] != null && criteria(_items[i]))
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
                if (_items[i] != null)
                    action(_items[i]);
            }
        }

        public bool Remove(Guid id)
        {
            int index = -1;
            for (int i = 0; i < _count; i++)
            {
                if (_items[i] != null && _items[i].Id == id)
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
                if (_items[i] != null)
                    yield return _items[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    public class SynchronizedRepository<T> : IRepository<T> where T : Entity
    {
        private readonly IRepository<T> _innerRepository;
        private readonly object _syncRoot = new object();

        public SynchronizedRepository(IRepository<T> innerRepository)
        {
            Guard.AgainstNull(innerRepository, nameof(innerRepository));
            _innerRepository = innerRepository;
        }

        public int Count
        {
            get
            {
                lock (_syncRoot)
                {
                    return _innerRepository.Count;
                }
            }
        }

        public void Add(T entity)
        {
            lock (_syncRoot)
            {
                _innerRepository.Add(entity);
            }
        }

        public T GetById(Guid id)
        {
            lock (_syncRoot)
            {
                return _innerRepository.GetById(id);
            }
        }

        public Result<T> TryGetById(Guid id)
        {
            lock (_syncRoot)
            {
                return _innerRepository.TryGetById(id);
            }
        }

        public IEnumerable<T> Filter(Predicate<T> criteria)
        {
            lock (_syncRoot)
            {
                return _innerRepository.Filter(criteria).ToList();
            }
        }

        public IEnumerable<T> SortBy<TKey>(Func<T, TKey> keySelector, bool descending = false)
        {
            lock (_syncRoot)
            {
                return _innerRepository.SortBy(keySelector, descending).ToList();
            }
        }

        public void ForEach(Action<T> action)
        {
            Guard.AgainstNull(action, nameof(action));
            List<T> snapshot;
            lock (_syncRoot)
            {
                snapshot = _innerRepository.ToList();
            }
            foreach (T item in snapshot)
            {
                action(item);
            }
        }

        public bool Remove(Guid id)
        {
            lock (_syncRoot)
            {
                return _innerRepository.Remove(id);
            }
        }

        public IEnumerator<T> GetEnumerator()
        {
            List<T> snapshot;
            lock (_syncRoot)
            {
                snapshot = _innerRepository.ToList();
            }
            return snapshot.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    public class SilentNotificationService : INotificationService
    {
        public void Notify(string recipient, string message)
        {
        }
    }

    public class LibraryService
    {
        private readonly IRepository<LibraryItem> _itemRepository;
        private readonly IRepository<Reader> _readerRepository;
        private readonly INotificationService _notificationService;
        private readonly object _borrowLock = new object();
        private readonly bool _useSynchronization;

        public event EventHandler<LibraryEventArgs> LibraryStateChanged;

        public LibraryService(
            IRepository<LibraryItem> itemRepository,
            IRepository<Reader> readerRepository,
            INotificationService notificationService,
            bool useSynchronization = true)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));
            Guard.AgainstNull(notificationService, nameof(notificationService));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
            _notificationService = notificationService;
            _useSynchronization = useSynchronization;
        }

        public void RegisterItem(LibraryItem item)
        {
            _itemRepository.Add(item);
            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemAdded, item));
        }

        public Result<LibraryItem> TryBorrowItem(Guid itemId, Guid readerId)
        {
            if (_useSynchronization)
            {
                lock (_borrowLock)
                {
                    return ExecuteBorrowInternal(itemId, readerId);
                }
            }

            return ExecuteBorrowInternal(itemId, readerId);
        }

        private Result<LibraryItem> ExecuteBorrowInternal(Guid itemId, Guid readerId)
        {
            Result<LibraryItem> itemResult = _itemRepository.TryGetById(itemId);
            if (!itemResult.IsSuccess)
                return Result<LibraryItem>.Failure($"Помилка видачі: {itemResult.ErrorMessage}");

            Result<Reader> readerResult = _readerRepository.TryGetById(readerId);
            if (!readerResult.IsSuccess)
                return Result<LibraryItem>.Failure($"Помилка видачі: {readerResult.ErrorMessage}");

            LibraryItem item = itemResult.Value;
            Reader reader = readerResult.Value;

            if (!item.IsAvailable)
                return Result<LibraryItem>.Failure($"Видання \"{item.Title}\" недоступне для видачі (вже на руках).");

            Thread.Sleep(5);

            item.Borrow(readerId);
            _notificationService.Notify(reader.FullName, $"Вам видано \"{item.Title}\".");
            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemBorrowed, item, reader));
            return Result<LibraryItem>.Success(item);
        }

        public Result<LibraryItem> TryReturnItem(Guid itemId)
        {
            lock (_borrowLock)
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

                if (previousReader != null)
                {
                    _notificationService.Notify(previousReader.FullName, $"Повернено \"{item.Title}\".");
                }

                OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemReturned, item, previousReader));
                return Result<LibraryItem>.Success(item);
            }
        }

        public async Task<int> ImportItemsBatchAsync(
            IEnumerable<LibraryItem> items,
            CancellationToken cancellationToken)
        {
            Guard.AgainstNull(items, nameof(items));
            int importedCount = 0;

            await Task.Run(() =>
            {
                foreach (LibraryItem item in items)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    Thread.Sleep(25);
                    RegisterItem(item);
                    importedCount++;
                }
            }, cancellationToken);

            return importedCount;
        }

        protected virtual void OnLibraryStateChanged(LibraryEventArgs e)
        {
            LibraryStateChanged?.Invoke(this, e);
        }
    }

    public class StatisticsTrackerSubscriber : ILibraryEventSubscriber
    {
        private int _totalItemsAdded;
        private int _totalBorrows;
        private int _totalReturns;

        public int TotalItemsAdded => Volatile.Read(ref _totalItemsAdded);
        public int TotalBorrows => Volatile.Read(ref _totalBorrows);
        public int TotalReturns => Volatile.Read(ref _totalReturns);

        public void Subscribe(LibraryService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.LibraryStateChanged += OnStateChanged;
        }

        public void Unsubscribe(LibraryService service)
        {
            Guard.AgainstNull(service, nameof(service));
            service.LibraryStateChanged -= OnStateChanged;
        }

        private void OnStateChanged(object sender, LibraryEventArgs e)
        {
            switch (e.ActionType)
            {
                case LibraryActionType.ItemAdded:
                    Interlocked.Increment(ref _totalItemsAdded);
                    break;
                case LibraryActionType.ItemBorrowed:
                    Interlocked.Increment(ref _totalBorrows);
                    break;
                case LibraryActionType.ItemReturned:
                    Interlocked.Increment(ref _totalReturns);
                    break;
            }
        }
    }

    class Program
    {
        static async Task Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            Console.WriteLine("=== 1. ДЕМОНСТРАЦІЯ RACE CONDITION (БЕЗ СИНХРОНІЗАЦІЇ) ===");
            await RunConcurrencyScenario(useSynchronization: false);

            Console.WriteLine("\n=== 2. ДЕМОНСТРАЦІЯ ПОТОКОБЕЗПЕЧНОЇ РОБОТИ (ІЗ СИНХРОНІЗАЦІЄЮ) ===");
            await RunConcurrencyScenario(useSynchronization: true);

            Console.WriteLine("\n=== 3. ПАРАЛЕЛЬНИЙ ІМПОРТ ТА СКАСУВАННЯ ЧЕРЕЗ CANCELLATIONTOKEN ===");
            await RunCancellationScenario();
        }

        static async Task RunConcurrencyScenario(bool useSynchronization)
        {
            IRepository<LibraryItem> baseItems = new DomainCollection<LibraryItem>(16);
            IRepository<Reader> baseReaders = new DomainCollection<Reader>(16);

            IRepository<LibraryItem> itemRepo = useSynchronization
                ? new SynchronizedRepository<LibraryItem>(baseItems)
                : baseItems;

            IRepository<Reader> readerRepo = useSynchronization
                ? new SynchronizedRepository<Reader>(baseReaders)
                : baseReaders;

            LibraryService service = new LibraryService(
                itemRepo,
                readerRepo,
                new SilentNotificationService(),
                useSynchronization);

            StatisticsTrackerSubscriber stats = new StatisticsTrackerSubscriber();
            stats.Subscribe(service);

            const int parallelAdditions = 40;
            int addExceptions = 0;

            Task[] addTasks = Enumerable.Range(1, parallelAdditions)
                .Select(i => Task.Run(() =>
                {
                    try
                    {
                        Book book = new Book($"Книга #{i}", 2020, $"Автор {i}", 200 + i);
                        service.RegisterItem(book);
                    }
                    catch (Exception)
                    {
                        Interlocked.Increment(ref addExceptions);
                    }
                }))
                .ToArray();

            await Task.WhenAll(addTasks);

            Console.WriteLine($"Паралельне додавання {parallelAdditions} книг:");
            Console.WriteLine($" - Фактично збережено в колекції: {itemRepo.Count} (очікувалось: {parallelAdditions})");
            Console.WriteLine($" - Помилок при паралельному записі: {addExceptions}");

            Book rareBook = new Book("Унікальне видання (1 примірник)", 2026, "Роберт Мартін", 500);
            service.RegisterItem(rareBook);

            const int competingReadersCount = 15;
            List<Reader> readers = new List<Reader>();
            for (int i = 0; i < competingReadersCount; i++)
            {
                Reader r = new Reader($"Читач #{i + 1}");
                readerRepo.Add(r);
                readers.Add(r);
            }

            int successfulBorrows = 0;
            int rejectedBorrows = 0;

            Task[] borrowTasks = readers
                .Select(reader => Task.Run(() =>
                {
                    Result<LibraryItem> res = service.TryBorrowItem(rareBook.Id, reader.Id);
                    if (res.IsSuccess)
                        Interlocked.Increment(ref successfulBorrows);
                    else
                        Interlocked.Increment(ref rejectedBorrows);
                }))
                .ToArray();

            await Task.WhenAll(borrowTasks);

            Console.WriteLine($"Конкурентна спроба {competingReadersCount} читачів взяти одну книгу:");
            Console.WriteLine($" - Успішних видач: {successfulBorrows} (очікувалось: 1)");
            Console.WriteLine($" - Відхилених запитів: {rejectedBorrows} (очікувалось: {competingReadersCount - 1})");
        }

        static async Task RunCancellationScenario()
        {
            IRepository<LibraryItem> itemRepo = new SynchronizedRepository<LibraryItem>(new DomainCollection<LibraryItem>());
            IRepository<Reader> readerRepo = new SynchronizedRepository<Reader>(new DomainCollection<Reader>());
            LibraryService service = new LibraryService(itemRepo, readerRepo, new SilentNotificationService(), true);

            List<LibraryItem> largeBatch = Enumerable.Range(1, 50)
                .Select(i => (LibraryItem)new Book($"Пакетне видання №{i}", 2024, "Колектив авторів", 300))
                .ToList();

            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                cts.CancelAfter(TimeSpan.FromMilliseconds(180));

                try
                {
                    int imported = await service.ImportItemsBatchAsync(largeBatch, cts.Token);
                    Console.WriteLine($"Імпорт завершено повністю. Додано: {imported}");
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine($"Операцію пакетного імпорту контрольовано скасовано за допомогою CancellationToken!");
                    Console.WriteLine($"Кількість встигнутих та коректно збережених книг до моменту скасування: {itemRepo.Count} із {largeBatch.Count}");
                }
            }
        }
    }
}