using System;
using System.Collections;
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

            item.Borrow(readerId);
            _notificationService.Notify(reader.FullName, $"Вам видано \"{item.Title}\".");
            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemBorrowed, item, reader));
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

            if (previousReader != null)
            {
                _notificationService.Notify(previousReader.FullName, $"Повернено \"{item.Title}\".");
            }

            OnLibraryStateChanged(new LibraryEventArgs(LibraryActionType.ItemReturned, item, previousReader));
            return Result<LibraryItem>.Success(item);
        }

        protected virtual void OnLibraryStateChanged(LibraryEventArgs e)
        {
            LibraryStateChanged?.Invoke(this, e);
        }
    }

    public class CategoryStatisticsDto
    {
        public string Category { get; set; }
        public int TotalCount { get; set; }
        public int AvailableCount { get; set; }
        public int BorrowedCount { get; set; }
        public double AvailabilityRate { get; set; }
    }

    public class BorrowedItemReportDto
    {
        public string ItemTitle { get; set; }
        public int PublicationYear { get; set; }
        public string ReaderName { get; set; }
        public string TicketNumber { get; set; }
    }

    public class LibraryAnalyticsService
    {
        private readonly IRepository<LibraryItem> _itemRepository;
        private readonly IRepository<Reader> _readerRepository;

        public LibraryAnalyticsService(
            IRepository<LibraryItem> itemRepository,
            IRepository<Reader> readerRepository)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
        }

        public IEnumerable<Book> GetAvailableModernBooks(int minYear)
        {
            return _itemRepository
                .OfType<Book>()
                .Where(book => book.IsAvailable && book.PublicationYear >= minYear)
                .OrderByDescending(book => book.PublicationYear)
                .ThenBy(book => book.Title);
        }

        public IEnumerable<BorrowedItemReportDto> GetActiveBorrowsReport()
        {
            return _itemRepository
                .Where(item => !item.IsAvailable && item.BorrowedByReaderId.HasValue)
                .Join(
                    _readerRepository,
                    item => item.BorrowedByReaderId.Value,
                    reader => reader.Id,
                    (item, reader) => new BorrowedItemReportDto
                    {
                        ItemTitle = item.Title,
                        PublicationYear = item.PublicationYear,
                        ReaderName = reader.FullName,
                        TicketNumber = reader.TicketNumber
                    })
                .OrderBy(dto => dto.ReaderName)
                .ThenBy(dto => dto.ItemTitle);
        }

        public IEnumerable<CategoryStatisticsDto> GetCategoryStatistics()
        {
            return _itemRepository
                .GroupBy(item => item is Book ? "Книги" : "Журнали")
                .Select(group =>
                {
                    int total = group.Count();
                    int available = group.Count(i => i.IsAvailable);
                    int borrowed = total - available;

                    return new CategoryStatisticsDto
                    {
                        Category = group.Key,
                        TotalCount = total,
                        AvailableCount = available,
                        BorrowedCount = borrowed,
                        AvailabilityRate = total > 0 ? Math.Round((double)available / total * 100, 1) : 0
                    };
                })
                .OrderByDescending(stat => stat.TotalCount);
        }

        public (int TotalBooks, int TotalPages, double AveragePages, string LargestBookTitle) GetBooksPageMetrics()
        {
            List<Book> books = _itemRepository.OfType<Book>().ToList();
            if (books.Count == 0)
                return (0, 0, 0, "Відсутні");

            int totalPages = books.Sum(b => b.PageCount);
            double avgPages = Math.Round(books.Average(b => b.PageCount), 1);
            Book largestBook = books.OrderByDescending(b => b.PageCount).First();

            return (books.Count, totalPages, avgPages, $"{largestBook.Title} ({largestBook.PageCount} стор.)");
        }

        public IEnumerable<(string Author, int BooksCount, int TotalPages)> GetTopAuthorsByPages(int topCount)
        {
            Guard.AgainstNonPositive(topCount, nameof(topCount));

            return _itemRepository
                .OfType<Book>()
                .GroupBy(b => b.Author)
                .Select(g => (
                    Author: g.Key,
                    BooksCount: g.Count(),
                    TotalPages: g.Sum(b => b.PageCount)
                ))
                .OrderByDescending(x => x.TotalPages)
                .ThenByDescending(x => x.BooksCount)
                .Take(topCount);
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            IRepository<LibraryItem> itemRepository = new DomainCollection<LibraryItem>();
            IRepository<Reader> readerRepository = new DomainCollection<Reader>();
            INotificationService notificationService = new SilentNotificationService();

            LibraryService libraryService = new LibraryService(itemRepository, readerRepository, notificationService);
            LibraryAnalyticsService analyticsService = new LibraryAnalyticsService(itemRepository, readerRepository);

            Reader reader1 = new Reader("Олександр Коваленко", 1);
            Reader reader2 = new Reader("Марія Бондаренко", 2);
            Reader reader3 = new Reader("Ігор Мельник", 3);

            readerRepository.Add(reader1);
            readerRepository.Add(reader2);
            readerRepository.Add(reader3);

            Book b1 = new Book("Чистий код", 2008, "Роберт Мартін", 464);
            Book b2 = new Book("Чиста архітектура", 2017, "Роберт Мартін", 432);
            Book b3 = new Book("Рефакторинг", 2018, "Мартін Фаулер", 448);
            Book b4 = new Book("Кобзар", 1840, "Тарас Шевченко", 720);
            Book b5 = new Book("CLR via C#", 2012, "Джеффрі Ріхтер", 896);
            Magazine m1 = new Magazine("National Geographic", 2025, 11, "National Geographic Partners");
            Magazine m2 = new Magazine("Forbes Україна", 2026, 2, "УЯВИ!");
            Magazine m3 = new Magazine("Science", 2024, 48, "AAAS");

            libraryService.RegisterItem(b1);
            libraryService.RegisterItem(b2);
            libraryService.RegisterItem(b3);
            libraryService.RegisterItem(b4);
            libraryService.RegisterItem(b5);
            libraryService.RegisterItem(m1);
            libraryService.RegisterItem(m2);
            libraryService.RegisterItem(m3);

            libraryService.TryBorrowItem(b1.Id, reader1.Id);
            libraryService.TryBorrowItem(m1.Id, reader1.Id);
            libraryService.TryBorrowItem(b5.Id, reader2.Id);

            Console.WriteLine("=== ЗАПИТ 1: ФІЛЬТРАЦІЯ ТА СОРТУВАННЯ (ДОСТУПНІ КНИГИ ВІД 2010 РОКУ) ===");
            foreach (Book book in analyticsService.GetAvailableModernBooks(2010))
            {
                Console.WriteLine($" - {book.PublicationYear} | \"{book.Title}\" — {book.Author} ({book.PageCount} стор.)");
            }

            Console.WriteLine("\n=== ЗАПИТ 2: JOIN ТА ПРОЄКЦІЯ (ЗВІТ ПРО ВИДАНІ ЕКЗЕМПЛЯРИ) ===");
            foreach (BorrowedItemReportDto report in analyticsService.GetActiveBorrowsReport())
            {
                Console.WriteLine($" - Читач: {report.ReaderName} [{report.TicketNumber}] -> \"{report.ItemTitle}\" ({report.PublicationYear})");
            }

            Console.WriteLine("\n=== ЗАПИТ 3: ГРУПУВАННЯ ТА ПІДСУМКОВА СТАТИСТИКА ЗА КАТЕГОРІЯМИ ===");
            foreach (CategoryStatisticsDto stat in analyticsService.GetCategoryStatistics())
            {
                Console.WriteLine($" - {stat.Category}: Всього = {stat.TotalCount}, Доступно = {stat.AvailableCount}, Видано = {stat.BorrowedCount} (Доступність: {stat.AvailabilityRate}%)");
            }

            Console.WriteLine("\n=== ЗАПИТ 4: АГРЕГУВАННЯ ОБСЯГУ КНИЖКОВОГО ФОНДУ ===");
            var pageMetrics = analyticsService.GetBooksPageMetrics();
            Console.WriteLine($" - Кількість книг: {pageMetrics.TotalBooks}");
            Console.WriteLine($" - Загальна кількість сторінок: {pageMetrics.TotalPages}");
            Console.WriteLine($" - Середній обсяг книги: {pageMetrics.AveragePages} стор.");
            Console.WriteLine($" - Найбільша книга: {pageMetrics.LargestBookTitle}");

            Console.WriteLine("\n=== ЗАПИТ 5: ГРУПУВАННЯ ЗА АВТОРАМИ (ТОП-3 ЗА КІЛЬКІСТЮ СТОРІНОК) ===");
            foreach (var authorStat in analyticsService.GetTopAuthorsByPages(3))
            {
                Console.WriteLine($" - {authorStat.Author}: книг = {authorStat.BooksCount}, сумарно сторінок = {authorStat.TotalPages}");
            }

            Console.WriteLine("\n=== ДЕМОНСТРАЦІЯ ВІДКЛАДЕНОГО ВИКОНАННЯ (DEFERRED) ТА МАТЕРІАЛІЗАЦІЇ (IMMEDIATE) ===");

            IEnumerable<Magazine> deferredMagazinesQuery = itemRepository
                .OfType<Magazine>()
                .Where(m => m.IsAvailable);

            List<Magazine> materializedMagazinesSnapshot = deferredMagazinesQuery.ToList();

            Console.WriteLine($"До видачі журналу 'Forbes Україна':");
            Console.WriteLine($" - Відкладений запит (deferred): {deferredMagazinesQuery.Count()} доступних журналів");
            Console.WriteLine($" - Матеріалізований список (.ToList()): {materializedMagazinesSnapshot.Count} доступних журналів");

            libraryService.TryBorrowItem(m2.Id, reader3.Id);

            Console.WriteLine($"\nПісля видачі журналу 'Forbes Україна' (без перестворення запиту):");
            Console.WriteLine($" - Відкладений запит (переобчислився при зверненні): {deferredMagazinesQuery.Count()} доступних журналів");
            foreach (Magazine mag in deferredMagazinesQuery)
            {
                Console.WriteLine($"   * {mag.Title}");
            }

            Console.WriteLine($" - Матеріалізований список (зберіг стан на момент .ToList()): {materializedMagazinesSnapshot.Count} доступних журналів");
            foreach (Magazine mag in materializedMagazinesSnapshot)
            {
                Console.WriteLine($"   * {mag.Title}");
            }
        }
    }
}