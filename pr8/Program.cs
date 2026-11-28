using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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

    public class ExternalCatalogException : Exception
    {
        public string SourceName { get; }

        public ExternalCatalogException(string sourceName, string message)
            : base(message)
        {
            SourceName = sourceName;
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

    public interface IExternalCatalogGateway
    {
        Task<IReadOnlyList<LibraryItem>> FetchNewArrivalsAsync(string category, CancellationToken cancellationToken = default);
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

            _items[_count++] = entity;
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

    public class SimulatedExternalCatalogGateway : IExternalCatalogGateway
    {
        public async Task<IReadOnlyList<LibraryItem>> FetchNewArrivalsAsync(
            string category,
            CancellationToken cancellationToken = default)
        {
            Guard.AgainstNullOrWhiteSpace(category, nameof(category));

            await Task.Delay(350, cancellationToken);

            if (category.Equals("UnavailableSource", StringComparison.OrdinalIgnoreCase))
            {
                throw new ExternalCatalogException(
                    "NationalBookRegistryAPI",
                    "Зовнішній API-каталог тимчасово недоступний (HTTP 503).");
            }

            await Task.Delay(250, cancellationToken);

            return new List<LibraryItem>
            {
                new Book("Прагматичний програміст", 2019, "Ендрю Гант, Девід Томас", 352),
                new Book("Шаблони проєктування", 1994, "Еріх Гамма та ін.", 395),
                new Magazine("MIT Technology Review", 2026, 4, "MIT")
            };
        }
    }

    public class CatalogItemSnapshotDto
    {
        public Guid Id { get; set; }
        public string Type { get; set; }
        public string Title { get; set; }
        public int PublicationYear { get; set; }
        public bool IsAvailable { get; set; }
        public string Details { get; set; }
    }

    public class LibraryService
    {
        private readonly IRepository<LibraryItem> _itemRepository;
        private readonly IRepository<Reader> _readerRepository;
        private readonly INotificationService _notificationService;
        private readonly object _borrowLock = new object();

        public event EventHandler<LibraryEventArgs> LibraryStateChanged;

        public LibraryService(
            IRepository<LibraryItem> itemRepository,
            IRepository<Reader> readerRepository,
            INotificationService notificationService)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));
            Guard.AgainstNull(notificationService, nameof(notificationService));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
            _notificationService = notificationService;
        }

        public void RegisterItem(LibraryItem item)
        {
            _itemRepository.Add(item);
            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemAdded, item));
        }

        public Result<LibraryItem> TryBorrowItem(Guid itemId, Guid readerId)
        {
            lock (_borrowLock)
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
                    return Result<LibraryItem>.Failure($"Видання \"{item.Title}\" недоступне для видачі.");

                item.Borrow(readerId);
                _notificationService.Notify(reader.FullName, $"Вам видано \"{item.Title}\".");
                OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemBorrowed, item, reader));
                return Result<LibraryItem>.Success(item);
            }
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

        public async Task<int> SyncFromExternalCatalogAsync(
            IExternalCatalogGateway gateway,
            string category,
            CancellationToken cancellationToken = default)
        {
            Guard.AgainstNull(gateway, nameof(gateway));

            IReadOnlyList<LibraryItem> arrivals = await gateway
                .FetchNewArrivalsAsync(category, cancellationToken)
                .ConfigureAwait(false);

            int addedCount = 0;
            foreach (LibraryItem item in arrivals)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(80, cancellationToken).ConfigureAwait(false);
                RegisterItem(item);
                addedCount++;
            }

            return addedCount;
        }

        public async Task<string> ExportCatalogReportToFileAsync(
            string filePath,
            CancellationToken cancellationToken = default)
        {
            Guard.AgainstNullOrWhiteSpace(filePath, nameof(filePath));
            cancellationToken.ThrowIfCancellationRequested();

            List<CatalogItemSnapshotDto> snapshot = _itemRepository
                .Select(item => new CatalogItemSnapshotDto
                {
                    Id = item.Id,
                    Type = item is Book ? "Book" : "Magazine",
                    Title = item.Title,
                    PublicationYear = item.PublicationYear,
                    IsAvailable = item.IsAvailable,
                    Details = item.GetInfo()
                })
                .ToList();

            JsonSerializerOptions options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            string jsonPayload = JsonSerializer.Serialize(snapshot, options);

            await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(filePath, jsonPayload, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

            return filePath;
        }

        public async Task<IReadOnlyList<CatalogItemSnapshotDto>> ReadCatalogReportFromFileAsync(
            string filePath,
            CancellationToken cancellationToken = default)
        {
            Guard.AgainstNullOrWhiteSpace(filePath, nameof(filePath));
            cancellationToken.ThrowIfCancellationRequested();

            if (!File.Exists(filePath))
                throw new FileNotFoundException("Файл звіту каталогу не знайдено.", filePath);

            string jsonPayload = await File.ReadAllTextAsync(filePath, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
            List<CatalogItemSnapshotDto> items = JsonSerializer.Deserialize<List<CatalogItemSnapshotDto>>(jsonPayload);

            return items ?? new List<CatalogItemSnapshotDto>();
        }

        protected virtual void OnLibraryStateChanged(LibraryEventArgs e)
        {
            LibraryStateChanged?.Invoke(this, e);
        }
    }

    class Program
    {
        static async Task Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            IRepository<LibraryItem> itemRepository = new SynchronizedRepository<LibraryItem>(new DomainCollection<LibraryItem>());
            IRepository<Reader> readerRepository = new SynchronizedRepository<Reader>(new DomainCollection<Reader>());
            INotificationService notificationService = new SilentNotificationService();
            IExternalCatalogGateway externalGateway = new SimulatedExternalCatalogGateway();

            LibraryService libraryService = new LibraryService(itemRepository, readerRepository, notificationService);

            Reader reader1 = new Reader("Олександр Коваленко", 1);
            readerRepository.Add(reader1);

            Book initialBook = new Book("Чистий код", 2008, "Роберт Мартін", 464);
            libraryService.RegisterItem(initialBook);
            libraryService.TryBorrowItem(initialBook.Id, reader1.Id);

            string reportFilePath = Path.Combine(Path.GetTempPath(), $"library_catalog_{Guid.NewGuid():N}.json");

            try
            {
                Console.WriteLine("=== 1. НЕБЛОКУЮЧЕ АСИНХРОННЕ ВИКОНАННЯ (SYNC + EXPORT) ===");

                using (CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                {
                    Task<int> syncTask = libraryService.SyncFromExternalCatalogAsync(
                        externalGateway,
                        "SoftwareEngineering",
                        cts.Token);

                    while (!syncTask.IsCompleted)
                    {
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Головний потік не заблокований (очікування зовнішнього API)...");
                        await Task.Delay(180, cts.Token);
                    }

                    int syncedCount = await syncTask;
                    Console.WriteLine($"Синхронізацію завершено. Додано нових видань: {syncedCount}. Всього у фонді: {itemRepository.Count}");

                    string savedPath = await libraryService.ExportCatalogReportToFileAsync(reportFilePath, cts.Token);
                    Console.WriteLine($"Звіт успішно експортовано у файл: {savedPath}");

                    IReadOnlyList<CatalogItemSnapshotDto> loadedItems =
                        await libraryService.ReadCatalogReportFromFileAsync(savedPath, cts.Token);

                    Console.WriteLine($"Прочитано записів із JSON-звіту: {loadedItems.Count}");
                    foreach (CatalogItemSnapshotDto dto in loadedItems)
                    {
                        Console.WriteLine($" - [{dto.Type}] \"{dto.Title}\" ({dto.PublicationYear}) | Доступно: {dto.IsAvailable}");
                    }
                }

                Console.WriteLine("\n=== 2. СКАСУВАННЯ АСИНХРОННОЇ ОПЕРАЦІЇ ЧЕРЕЗ CANCELLATIONTOKEN ===");

                using (CancellationTokenSource cancelCts = new CancellationTokenSource())
                {
                    cancelCts.CancelAfter(TimeSpan.FromMilliseconds(220));

                    try
                    {
                        await libraryService.SyncFromExternalCatalogAsync(
                            externalGateway,
                            "ComputerScience",
                            cancelCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        Console.WriteLine("[OperationCanceledException] Асинхронний запит до зовнішнього каталогу успішно скасовано за таймаутом.");
                    }
                }

                Console.WriteLine("\n=== 3. ОБРОБКА ВИНЯТКІВ В АСИНХРОННИХ МЕТОДАХ ===");

                try
                {
                    await libraryService.SyncFromExternalCatalogAsync(
                        externalGateway,
                        "UnavailableSource",
                        CancellationToken.None);
                }
                catch (ExternalCatalogException ex)
                {
                    Console.WriteLine($"[ExternalCatalogException | Джерело: {ex.SourceName}]: {ex.Message}");
                }

                try
                {
                    await libraryService.ReadCatalogReportFromFileAsync(
                        Path.Combine(Path.GetTempPath(), "non_existent_report.json"),
                        CancellationToken.None);
                }
                catch (FileNotFoundException ex)
                {
                    Console.WriteLine($"[FileNotFoundException]: {ex.Message}");
                }
            }
            finally
            {
                if (File.Exists(reportFilePath))
                {
                    File.Delete(reportFilePath);
                }
            }
        }
    }
}