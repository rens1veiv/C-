using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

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

    public class ReportExportException : Exception
    {
        public string FilePath { get; }

        public ReportExportException(string filePath, string message, Exception innerException = null)
            : base(message, innerException)
        {
            FilePath = filePath;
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

    public class SilentNotificationService : INotificationService
    {
        public void Notify(string recipient, string message)
        {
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
                return Result<LoanRecord>.Failure($"Читач {reader.FullName} має заблокований квиток.");

            if (!item.IsAvailable)
                return Result<LoanRecord>.Failure($"Видання \"{item.Title}\" вже видано.");

            int activeReaderLoans = _loanRepository.Count(l => l.ReaderId == readerId && !l.IsClosed);
            if (activeReaderLoans >= MaxActiveLoansPerReader)
                return Result<LoanRecord>.Failure($"Перевищено ліміт активних видач для читача {reader.FullName}.");

            LoanRecord loan = new LoanRecord(item.Id, reader.Id, loanDays);
            item.MarkAsBorrowed();
            _loanRepository.Add(loan);

            _notificationService.Notify(reader.FullName, $"Оформлено видачу \"{item.Title}\".");
            RaiseStateChanged(LibraryActionType.LoanCreated, $"Видано \"{item.Title}\" читачу {reader.FullName}.");

            return Result<LoanRecord>.Success(loan);
        }

        public Result<LoanRecord> ReturnItemByLoanId(Guid loanId)
        {
            Result<LoanRecord> loanResult = _loanRepository.TryGetById(loanId);
            if (!loanResult.IsSuccess)
                return Result<LoanRecord>.Failure(loanResult.ErrorMessage);

            LoanRecord loan = loanResult.Value;
            if (loan.IsClosed)
                return Result<LoanRecord>.Failure("Цей запис видачі вже закрито.");

            LibraryItem item = _itemRepository.GetById(loan.ItemId);
            Reader reader = _readerRepository.GetById(loan.ReaderId);

            if (item is null)
                return Result<LoanRecord>.Failure("Пов'язане видання не знайдено.");

            loan.Close();
            item.MarkAsReturned();

            if (reader != null)
            {
                _notificationService.Notify(reader.FullName, $"Повернення \"{item.Title}\" підтверджено.");
            }

            RaiseStateChanged(LibraryActionType.LoanClosed, $"Повернено \"{item.Title}\" від читача {reader?.FullName ?? "Невідомий"}.");
            return Result<LoanRecord>.Success(loan);
        }

        private void RaiseStateChanged(LibraryActionType actionType, string description)
        {
            StateChanged?.Invoke(this, new LibraryEventArgs(actionType, description));
        }
    }

    public class AuditLogCollector : ILibraryEventSubscriber
    {
        private readonly List<LibraryEventArgs> _entries = new List<LibraryEventArgs>();

        public IReadOnlyList<LibraryEventArgs> Entries => _entries.AsReadOnly();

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
            _entries.Add(e);
        }
    }

    public class LibrarySummaryStatisticsDto
    {
        public int TotalItems { get; set; }
        public int BooksCount { get; set; }
        public int MagazinesCount { get; set; }
        public int AvailableItems { get; set; }
        public int BorrowedItems { get; set; }
        public int TotalReaders { get; set; }
        public int ActiveReaders { get; set; }
        public int TotalLoans { get; set; }
        public int ActiveLoans { get; set; }
        public int ClosedLoans { get; set; }
        public double AverageBookPages { get; set; }
    }

    public class CatalogItemReportDto
    {
        public Guid Id { get; set; }
        public string ItemType { get; set; }
        public string Title { get; set; }
        public int PublicationYear { get; set; }
        public string CreatorOrPublisher { get; set; }
        public string SpecificMetric { get; set; }
        public string Status { get; set; }
        public string CurrentHolder { get; set; }
    }

    public class LoanOperationReportDto
    {
        public Guid LoanId { get; set; }
        public string ItemTitle { get; set; }
        public string ReaderName { get; set; }
        public string TicketNumber { get; set; }
        public DateTime BorrowedAt { get; set; }
        public DateTime DueDate { get; set; }
        public DateTime? ReturnedAt { get; set; }
        public string Status { get; set; }
    }

    public class AuditEntryReportDto
    {
        public DateTime Timestamp { get; set; }
        public string ActionType { get; set; }
        public string Description { get; set; }
    }

    public class LibrarySystemStateReport
    {
        public string ReportTitle { get; set; }
        public DateTime GeneratedAt { get; set; }
        public LibrarySummaryStatisticsDto Statistics { get; set; }
        public List<CatalogItemReportDto> CatalogItems { get; set; }
        public List<LoanOperationReportDto> LoanOperations { get; set; }
        public List<AuditEntryReportDto> OperationLog { get; set; }
    }

    public class ReportValidationSummary
    {
        public bool IsValid { get; set; }
        public string ReportTitle { get; set; }
        public DateTime GeneratedAt { get; set; }
        public int CatalogRecordsCount { get; set; }
        public int LoanRecordsCount { get; set; }
        public int AuditLogRecordsCount { get; set; }
        public List<string> ValidationIssues { get; set; } = new List<string>();
    }

    public class LibraryReportingService
    {
        private readonly IRepository<LibraryItem> _itemRepository;
        private readonly IRepository<Reader> _readerRepository;
        private readonly IRepository<LoanRecord> _loanRepository;
        private readonly AuditLogCollector _auditLogCollector;
        private readonly JsonSerializerOptions _jsonOptions;

        public LibraryReportingService(
            IRepository<LibraryItem> itemRepository,
            IRepository<Reader> readerRepository,
            IRepository<LoanRecord> loanRepository,
            AuditLogCollector auditLogCollector)
        {
            Guard.AgainstNull(itemRepository, nameof(itemRepository));
            Guard.AgainstNull(readerRepository, nameof(readerRepository));
            Guard.AgainstNull(loanRepository, nameof(loanRepository));
            Guard.AgainstNull(auditLogCollector, nameof(auditLogCollector));

            _itemRepository = itemRepository;
            _readerRepository = readerRepository;
            _loanRepository = loanRepository;
            _auditLogCollector = auditLogCollector;

            _jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
        }

        public LibrarySystemStateReport BuildSystemReport()
        {
            List<LibraryItem> allItems = _itemRepository.ToList();
            List<Reader> allReaders = _readerRepository.ToList();
            List<LoanRecord> allLoans = _loanRepository.ToList();
            List<Book> books = allItems.OfType<Book>().ToList();

            LibrarySummaryStatisticsDto stats = new LibrarySummaryStatisticsDto
            {
                TotalItems = allItems.Count,
                BooksCount = books.Count,
                MagazinesCount = allItems.OfType<Magazine>().Count(),
                AvailableItems = allItems.Count(i => i.IsAvailable),
                BorrowedItems = allItems.Count(i => !i.IsAvailable),
                TotalReaders = allReaders.Count,
                ActiveReaders = allReaders.Count(r => r.IsActive),
                TotalLoans = allLoans.Count,
                ActiveLoans = allLoans.Count(l => !l.IsClosed),
                ClosedLoans = allLoans.Count(l => l.IsClosed),
                AverageBookPages = books.Any() ? Math.Round(books.Average(b => b.PageCount), 1) : 0
            };

            List<CatalogItemReportDto> catalogDtos = allItems
                .OrderBy(i => i.Title)
                .Select(item =>
                {
                    LoanRecord activeLoan = allLoans.FirstOrDefault(l => l.ItemId == item.Id && !l.IsClosed);
                    Reader holder = activeLoan != null ? _readerRepository.GetById(activeLoan.ReaderId) : null;

                    return new CatalogItemReportDto
                    {
                        Id = item.Id,
                        ItemType = item is Book ? "Книга" : "Журнал",
                        Title = item.Title,
                        PublicationYear = item.PublicationYear,
                        CreatorOrPublisher = item is Book b ? b.Author : ((Magazine)item).Publisher,
                        SpecificMetric = item is Book bk ? $"{bk.PageCount} стор." : $"Випуск №{((Magazine)item).IssueNumber}",
                        Status = item.IsAvailable ? "Доступно" : "Видано",
                        CurrentHolder = holder != null ? $"{holder.FullName} ({holder.TicketNumber})" : "У фонді бібліотеки"
                    };
                })
                .ToList();

            List<LoanOperationReportDto> loanDtos = allLoans
                .OrderBy(l => l.BorrowedAt)
                .Select(loan =>
                {
                    LibraryItem item = _itemRepository.GetById(loan.ItemId);
                    Reader reader = _readerRepository.GetById(loan.ReaderId);

                    return new LoanOperationReportDto
                    {
                        LoanId = loan.Id,
                        ItemTitle = item?.Title ?? "Невідоме видання",
                        ReaderName = reader?.FullName ?? "Невідомий читач",
                        TicketNumber = reader?.TicketNumber ?? "-",
                        BorrowedAt = loan.BorrowedAt,
                        DueDate = loan.DueDate,
                        ReturnedAt = loan.ReturnedAt,
                        Status = loan.IsClosed ? "Закрито" : "Активна"
                    };
                })
                .ToList();

            List<AuditEntryReportDto> auditDtos = _auditLogCollector.Entries
                .Select(e => new AuditEntryReportDto
                {
                    Timestamp = e.Timestamp,
                    ActionType = e.ActionType.ToString(),
                    Description = e.Description
                })
                .ToList();

            return new LibrarySystemStateReport
            {
                ReportTitle = "Зведений звіт про стан бібліотечного фонду та операцій",
                GeneratedAt = DateTime.Now,
                Statistics = stats,
                CatalogItems = catalogDtos,
                LoanOperations = loanDtos,
                OperationLog = auditDtos
            };
        }

        public Result<string> ExportReportToJson(LibrarySystemStateReport report, string filePath)
        {
            if (report is null)
                return Result<string>.Failure("Об'єкт звіту не може дорівнювати null.");

            if (string.IsNullOrWhiteSpace(filePath))
                return Result<string>.Failure("Шлях до файлу експорту не може бути порожнім.");

            try
            {
                string directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string jsonContent = JsonSerializer.Serialize(report, _jsonOptions);
                File.WriteAllText(filePath, jsonContent, Encoding.UTF8);

                return Result<string>.Success(Path.GetFullPath(filePath));
            }
            catch (ArgumentException ex)
            {
                return Result<string>.Failure($"Некоректний формат шляху до файлу '{filePath}': {ex.Message}");
            }
            catch (NotSupportedException ex)
            {
                return Result<string>.Failure($"Шлях містить недопустимі символи '{filePath}': {ex.Message}");
            }
            catch (PathTooLongException ex)
            {
                return Result<string>.Failure($"Перевищено максимальну довжину шляху до файлу: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                return Result<string>.Failure($"Відмовлено у доступі при записі у файл '{filePath}': {ex.Message}");
            }
            catch (DirectoryNotFoundException ex)
            {
                return Result<string>.Failure($"Не знайдено директорію або диск для шляху '{filePath}': {ex.Message}");
            }
            catch (IOException ex)
            {
                return Result<string>.Failure($"Помилка файлового вводу/виводу під час збереження звіту: {ex.Message}");
            }
        }

        public Result<string> ExportCatalogToCsv(LibrarySystemStateReport report, string filePath)
        {
            if (report is null)
                return Result<string>.Failure("Об'єкт звіту не може дорівнювати null.");

            if (string.IsNullOrWhiteSpace(filePath))
                return Result<string>.Failure("Шлях до CSV-файлу не може бути порожнім.");

            try
            {
                string directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                StringBuilder csvBuilder = new StringBuilder();
                csvBuilder.AppendLine("Id;Тип;Назва;Рік;Автор_Видавництво;Характеристика;Статус;Поточний_тримач");

                foreach (CatalogItemReportDto item in report.CatalogItems)
                {
                    csvBuilder.AppendLine(string.Join(";",
                        EscapeCsv(item.Id.ToString()),
                        EscapeCsv(item.ItemType),
                        EscapeCsv(item.Title),
                        item.PublicationYear,
                        EscapeCsv(item.CreatorOrPublisher),
                        EscapeCsv(item.SpecificMetric),
                        EscapeCsv(item.Status),
                        EscapeCsv(item.CurrentHolder)));
                }

                File.WriteAllText(filePath, csvBuilder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                return Result<string>.Success(Path.GetFullPath(filePath));
            }
            catch (Exception ex) when (
                ex is ArgumentException ||
                ex is NotSupportedException ||
                ex is PathTooLongException ||
                ex is UnauthorizedAccessException ||
                ex is DirectoryNotFoundException ||
                ex is IOException)
            {
                return Result<string>.Failure($"Помилка експорту CSV у файл '{filePath}': {ex.Message}");
            }
        }

        public Result<LibrarySystemStateReport> ReadReportFromJson(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return Result<LibrarySystemStateReport>.Failure("Шлях до файлу для зчитування не може бути порожнім.");

            try
            {
                if (!File.Exists(filePath))
                    return Result<LibrarySystemStateReport>.Failure($"Файл звіту не знайдено за шляхом: '{filePath}'.");

                string jsonContent = File.ReadAllText(filePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(jsonContent))
                    return Result<LibrarySystemStateReport>.Failure($"Файл '{filePath}' порожній і не містить даних звіту.");

                LibrarySystemStateReport deserializedReport =
                    JsonSerializer.Deserialize<LibrarySystemStateReport>(jsonContent, _jsonOptions);

                if (deserializedReport is null)
                    return Result<LibrarySystemStateReport>.Failure("Не вдалося десеріалізувати структуру звіту (результат null).");

                return Result<LibrarySystemStateReport>.Success(deserializedReport);
            }
            catch (JsonException ex)
            {
                return Result<LibrarySystemStateReport>.Failure($"Помилка структури JSON у файлі '{filePath}': {ex.Message}");
            }
            catch (Exception ex) when (
                ex is ArgumentException ||
                ex is NotSupportedException ||
                ex is UnauthorizedAccessException ||
                ex is IOException)
            {
                return Result<LibrarySystemStateReport>.Failure($"Помилка читання файлу '{filePath}': {ex.Message}");
            }
        }

        public Result<ReportValidationSummary> VerifyJsonReportFile(string filePath)
        {
            Result<LibrarySystemStateReport> readResult = ReadReportFromJson(filePath);
            if (!readResult.IsSuccess)
                return Result<ReportValidationSummary>.Failure(readResult.ErrorMessage);

            LibrarySystemStateReport report = readResult.Value;
            ReportValidationSummary summary = new ReportValidationSummary
            {
                ReportTitle = report.ReportTitle,
                GeneratedAt = report.GeneratedAt,
                CatalogRecordsCount = report.CatalogItems?.Count ?? 0,
                LoanRecordsCount = report.LoanOperations?.Count ?? 0,
                AuditLogRecordsCount = report.OperationLog?.Count ?? 0
            };

            if (string.IsNullOrWhiteSpace(report.ReportTitle))
                summary.ValidationIssues.Add("Відсутній заголовок звіту.");

            if (report.Statistics is null)
            {
                summary.ValidationIssues.Add("Відсутній блок підсумкової статистики.");
            }
            else
            {
                if (report.Statistics.TotalItems != summary.CatalogRecordsCount)
                    summary.ValidationIssues.Add($"Розбіжність кількості видань: у статистиці {report.Statistics.TotalItems}, у переліку {summary.CatalogRecordsCount}.");

                if (report.Statistics.TotalLoans != summary.LoanRecordsCount)
                    summary.ValidationIssues.Add($"Розбіжність кількості видач: у статистиці {report.Statistics.TotalLoans}, у журналі {summary.LoanRecordsCount}.");

                if (report.Statistics.AvailableItems + report.Statistics.BorrowedItems != report.Statistics.TotalItems)
                    summary.ValidationIssues.Add("Сума доступних та виданих примірників не дорівнює загальній кількості фонду.");
            }

            summary.IsValid = summary.ValidationIssues.Count == 0;
            return Result<ReportValidationSummary>.Success(summary);
        }

        private static string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "\"\"";

            string escaped = value.Replace("\"", "\"\"");
            return $"\"{escaped}\"";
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
            INotificationService notificationService = new SilentNotificationService();

            LibraryManagementService managementService = new LibraryManagementService(
                itemRepository,
                readerRepository,
                loanRepository,
                notificationService);

            AuditLogCollector auditCollector = new AuditLogCollector();
            auditCollector.Subscribe(managementService);

            LibraryReportingService reportingService = new LibraryReportingService(
                itemRepository,
                readerRepository,
                loanRepository,
                auditCollector);

            SeedDomainOperations(managementService);

            string tempDirectory = Path.Combine(Path.GetTempPath(), $"LibraryReports_{Guid.NewGuid():N}");
            string jsonReportPath = Path.Combine(tempDirectory, "library_state_report.json");
            string csvCatalogPath = Path.Combine(tempDirectory, "library_catalog.csv");

            try
            {
                Console.WriteLine("=== 1. ФОРМУВАННЯ ЗВЕДЕНОГО ЗВІТУ ПРО СТАН СИСТЕМИ ===");
                LibrarySystemStateReport report = reportingService.BuildSystemReport();

                Console.WriteLine($"Заголовок: {report.ReportTitle}");
                Console.WriteLine($"Дата формування: {report.GeneratedAt:dd.MM.yyyy HH:mm:ss}");
                Console.WriteLine($"Статистика фонду: всього={report.Statistics.TotalItems} (книг={report.Statistics.BooksCount}, журналів={report.Statistics.MagazinesCount}), " +
                                  $"доступно={report.Statistics.AvailableItems}, видано={report.Statistics.BorrowedItems}, " +
                                  $"середній обсяг книги={report.Statistics.AverageBookPages} стор.");
                Console.WriteLine($"Статистика операцій: всього видач={report.Statistics.TotalLoans} (активних={report.Statistics.ActiveLoans}, закритих={report.Statistics.ClosedLoans}), " +
                                  $"записів у журналі аудиту={report.OperationLog.Count}");

                Console.WriteLine("\n=== 2. ЕКСПОРТ ЗВІТУ У ФАЙЛИ (JSON ТА CSV) ===");
                Result<string> jsonExportResult = reportingService.ExportReportToJson(report, jsonReportPath);
                if (jsonExportResult.IsSuccess)
                    Console.WriteLine($"JSON-звіт успішно збережено: {jsonExportResult.Value}");

                Result<string> csvExportResult = reportingService.ExportCatalogToCsv(report, csvCatalogPath);
                if (csvExportResult.IsSuccess)
                    Console.WriteLine($"CSV-каталог успішно збережено: {csvExportResult.Value}");

                Console.WriteLine("\n=== 3. ПОВТОРНЕ ЗЧИТУВАННЯ ТА ПЕРЕВІРКА ЦІЛІСНОСТІ ЗВІТУ ===");
                Result<ReportValidationSummary> verifyResult = reportingService.VerifyJsonReportFile(jsonReportPath);
                if (verifyResult.IsSuccess)
                {
                    ReportValidationSummary summary = verifyResult.Value;
                    Console.WriteLine($"Перевірка структури файлу: {(summary.IsValid ? "УСПІШНО (дані консистентні)" : "ВИЯВЛЕНО РОЗБІЖНОСТІ")}");
                    Console.WriteLine($"Зчитано записів: каталог={summary.CatalogRecordsCount}, видачі={summary.LoanRecordsCount}, аудит={summary.AuditLogRecordsCount}");
                }

                Result<LibrarySystemStateReport> reloadedResult = reportingService.ReadReportFromJson(jsonReportPath);
                if (reloadedResult.IsSuccess)
                {
                    Console.WriteLine("\nЗчитаний перелік видань із файлу звіту:");
                    foreach (CatalogItemReportDto itemDto in reloadedResult.Value.CatalogItems)
                    {
                        Console.WriteLine($" - [{itemDto.ItemType}] \"{itemDto.Title}\" ({itemDto.PublicationYear}) | {itemDto.Status} | Тримач: {itemDto.CurrentHolder}");
                    }
                }

                Console.WriteLine("\n=== 4. ДЕМОНСТРАЦІЯ ОБРОБКИ ПОМИЛОК ФАЙЛОВОГО I/O ===");

                Result<LibrarySystemStateReport> missingFileResult =
                    reportingService.ReadReportFromJson(Path.Combine(tempDirectory, "missing_report.json"));
                PrintError("Спроба зчитати неіснуючий файл", missingFileResult);

                string corruptedJsonPath = Path.Combine(tempDirectory, "corrupted_report.json");
                File.WriteAllText(corruptedJsonPath, "{ \"ReportTitle\": \"Пошкоджений файл\", broken_json ", Encoding.UTF8);
                Result<LibrarySystemStateReport> corruptedResult = reportingService.ReadReportFromJson(corruptedJsonPath);
                PrintError("Спроба зчитати пошкоджений JSON-файл", corruptedResult);

                string invalidPath = Path.Combine(tempDirectory, "invalid\0name?.json");
                Result<string> invalidPathResult = reportingService.ExportReportToJson(report, invalidPath);
                PrintError("Спроба зберегти звіт за некоректним шляхом", invalidPathResult);

                using (FileStream lockStream = new FileStream(jsonReportPath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Result<string> lockedFileResult = reportingService.ExportReportToJson(report, jsonReportPath);
                    PrintError("Спроба перезаписати файл, зайнятий іншим процесом", lockedFileResult);
                }
            }
            finally
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
        }

        static void SeedDomainOperations(LibraryManagementService service)
        {
            var b1 = service.CreateBook("Чистий код", 2008, "Роберт Мартін", 464);
            var b2 = service.CreateBook("Програмування на C#", 2023, "Ендрю Троелсен", 1120);
            var b3 = service.CreateBook("Тіні забутих предків", 1911, "Михайло Коцюбинський", 240);
            var m1 = service.CreateMagazine("Forbes Україна", 2026, 3, "УЯВИ!");

            var r1 = service.RegisterReader("Олександр Коваленко");
            var r2 = service.RegisterReader("Марія Бондаренко");

            var loan1 = service.IssueItemToReader(b1.Value.Id, r1.Value.Id, 14);
            service.IssueItemToReader(m1.Value.Id, r2.Value.Id, 7);
            service.ReturnItemByLoanId(loan1.Value.Id);
            service.IssueItemToReader(b2.Value.Id, r1.Value.Id, 21);
        }

        static void PrintError<T>(string scenario, Result<T> result)
        {
            if (!result.IsSuccess)
            {
                Console.WriteLine($"  [Коректна обробка помилки] {scenario}:");
                Console.WriteLine($"   -> {result.ErrorMessage}");
            }
        }
    }
}