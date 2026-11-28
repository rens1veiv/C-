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

    public interface IEntityContainer<T> : IEnumerable<T> where T : Entity
    {
        int Count { get; }
        void Add(T entity);
        T FindById(Guid id);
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

        public abstract string ItemCategory { get; }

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
    }

    public class Book : LibraryItem
    {
        private string _author;
        private string _genre;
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

        public string Genre
        {
            get => _genre;
            set
            {
                Guard.AgainstNullOrWhiteSpace(value, nameof(Genre));
                _genre = value;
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

        public override string ItemCategory => "Книга";

        public Book(string title, int publicationYear, string author, string genre, int pageCount)
            : base(title, publicationYear)
        {
            Author = author;
            Genre = genre;
            PageCount = pageCount;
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

        public override string ItemCategory => "Журнал";

        public Magazine(string title, int publicationYear, int issueNumber, string publisher)
            : base(title, publicationYear)
        {
            IssueNumber = issueNumber;
            Publisher = publisher;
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
            private set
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
    }

    public class LoanRecord : Entity
    {
        public Guid ItemId { get; }
        public Guid ReaderId { get; }
        public DateTime BorrowedAt { get; }
        public DateTime DueDate { get; }
        public int PlannedLoanDays { get; }
        public DateTime? ReturnedAt { get; private set; }
        public bool IsClosed => ReturnedAt.HasValue;

        public LoanRecord(Guid itemId, Guid readerId, int loanDays)
        {
            Guard.AgainstNonPositive(loanDays, nameof(loanDays));
            ItemId = itemId;
            ReaderId = readerId;
            PlannedLoanDays = loanDays;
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

    public class LibraryContainer<T> : IEntityContainer<T> where T : Entity
    {
        private T[] _buffer;
        private int _count;
        private int _version;

        public int Count => _count;

        public LibraryContainer(int initialCapacity = 4)
        {
            Guard.AgainstNonPositive(initialCapacity, nameof(initialCapacity));
            _buffer = new T[initialCapacity];
            _count = 0;
            _version = 0;
        }

        public void Add(T entity)
        {
            Guard.AgainstNull(entity, nameof(entity));

            if (FindById(entity.Id) != null)
                throw new LibraryOperationException(entity.Id, $"Сутність із Id {entity.Id} вже міститься у контейнері.");

            if (_count == _buffer.Length)
            {
                T[] expanded = new T[_buffer.Length * 2];
                Array.Copy(_buffer, expanded, _count);
                _buffer = expanded;
            }

            _buffer[_count++] = entity;
            _version++;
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

        public bool Remove(Guid id)
        {
            int index = -1;
            for (int i = 0; i < _count; i++)
            {
                if (_buffer[i].Id == id)
                {
                    index = i;
                    break;
                }
            }

            if (index == -1)
                return false;

            for (int i = index; i < _count - 1; i++)
            {
                _buffer[i] = _buffer[i + 1];
            }

            _buffer[--_count] = null;
            _version++;
            return true;
        }

        public IEnumerator<T> GetEnumerator()
        {
            int expectedVersion = _version;
            for (int i = 0; i < _count; i++)
            {
                if (_version != expectedVersion)
                    throw new InvalidOperationException("Контейнер було змінено під час перебору елементів.");

                yield return _buffer[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    public class CategorySummaryDto
    {
        public string CategoryName { get; set; }
        public int TotalCount { get; set; }
        public int AvailableCount { get; set; }
        public int BorrowedCount { get; set; }
        public double AvailabilityRatePercent { get; set; }
    }

    public class GenrePageMetricsDto
    {
        public string Genre { get; set; }
        public int BooksCount { get; set; }
        public int TotalPages { get; set; }
        public double AveragePages { get; set; }
        public int MinPages { get; set; }
        public int MaxPages { get; set; }
    }

    public class ReaderActivityDto
    {
        public string ReaderFullName { get; set; }
        public string TicketNumber { get; set; }
        public int TotalLoansCount { get; set; }
        public int ActiveLoansCount { get; set; }
        public int ClosedLoansCount { get; set; }
        public double AverageLoanDays { get; set; }
    }

    public class PopularItemDto
    {
        public string Title { get; set; }
        public string Category { get; set; }
        public int TimesBorrowed { get; set; }
        public string CurrentStatus { get; set; }
    }

    public class LibraryAnalyticsReport
    {
        public DateTime GeneratedAt { get; set; }
        public int TotalCatalogItems { get; set; }
        public int TotalRegisteredReaders { get; set; }
        public int TotalLoanOperations { get; set; }
        public double OverallAverageBookPages { get; set; }
        public int OverallTotalBookPages { get; set; }
        public int MaxBookPages { get; set; }
        public int MinBookPages { get; set; }
        public double AverageLoanDurationDays { get; set; }
        public List<CategorySummaryDto> CategoryBreakdown { get; set; }
        public List<GenrePageMetricsDto> GenreMetrics { get; set; }
        public List<ReaderActivityDto> ReaderActivity { get; set; }
        public List<PopularItemDto> MostBorrowedItems { get; set; }
    }

    public class LibraryAnalyticsService
    {
        private readonly IEntityContainer<LibraryItem> _items;
        private readonly IEntityContainer<Reader> _readers;
        private readonly IEntityContainer<LoanRecord> _loans;

        public LibraryAnalyticsService(
            IEntityContainer<LibraryItem> items,
            IEntityContainer<Reader> readers,
            IEntityContainer<LoanRecord> loans)
        {
            Guard.AgainstNull(items, nameof(items));
            Guard.AgainstNull(readers, nameof(readers));
            Guard.AgainstNull(loans, nameof(loans));

            _items = items;
            _readers = readers;
            _loans = loans;
        }

        public LibraryAnalyticsReport BuildComprehensiveReport()
        {
            List<Book> allBooks = _items.OfType<Book>().ToList();

            List<CategorySummaryDto> categoryStats = _items
                .GroupBy(item => item.ItemCategory)
                .Select(group =>
                {
                    int total = group.Count();
                    int available = group.Count(i => i.IsAvailable);
                    int borrowed = total - available;

                    return new CategorySummaryDto
                    {
                        CategoryName = group.Key,
                        TotalCount = total,
                        AvailableCount = available,
                        BorrowedCount = borrowed,
                        AvailabilityRatePercent = total > 0 ? Math.Round((double)available / total * 100, 1) : 0
                    };
                })
                .OrderByDescending(c => c.TotalCount)
                .ToList();

            List<GenrePageMetricsDto> genreMetrics = allBooks
                .GroupBy(book => book.Genre)
                .Select(group => new GenrePageMetricsDto
                {
                    Genre = group.Key,
                    BooksCount = group.Count(),
                    TotalPages = group.Sum(b => b.PageCount),
                    AveragePages = Math.Round(group.Average(b => b.PageCount), 1),
                    MinPages = group.Min(b => b.PageCount),
                    MaxPages = group.Max(b => b.PageCount)
                })
                .OrderByDescending(g => g.BooksCount)
                .ThenBy(g => g.Genre)
                .ToList();

            List<ReaderActivityDto> readerActivity = _readers
                .GroupJoin(
                    _loans,
                    reader => reader.Id,
                    loan => loan.ReaderId,
                    (reader, readerLoans) =>
                    {
                        List<LoanRecord> loanList = readerLoans.ToList();
                        return new ReaderActivityDto
                        {
                            ReaderFullName = reader.FullName,
                            TicketNumber = reader.TicketNumber,
                            TotalLoansCount = loanList.Count,
                            ActiveLoansCount = loanList.Count(l => !l.IsClosed),
                            ClosedLoansCount = loanList.Count(l => l.IsClosed),
                            AverageLoanDays = loanList.Count > 0
                                ? Math.Round(loanList.Average(l => l.PlannedLoanDays), 1)
                                : 0
                        };
                    })
                .OrderByDescending(r => r.TotalLoansCount)
                .ThenBy(r => r.ReaderFullName)
                .ToList();

            List<PopularItemDto> popularItems = _loans
                .GroupBy(loan => loan.ItemId)
                .Join(
                    _items,
                    loanGroup => loanGroup.Key,
                    item => item.Id,
                    (loanGroup, item) => new PopularItemDto
                    {
                        Title = item.Title,
                        Category = item.ItemCategory,
                        TimesBorrowed = loanGroup.Count(),
                        CurrentStatus = item.IsAvailable ? "У фонді" : "На руках"
                    })
                .OrderByDescending(p => p.TimesBorrowed)
                .ThenBy(p => p.Title)
                .ToList();

            return new LibraryAnalyticsReport
            {
                GeneratedAt = DateTime.Now,
                TotalCatalogItems = _items.Count(),
                TotalRegisteredReaders = _readers.Count(),
                TotalLoanOperations = _loans.Count(),
                OverallAverageBookPages = allBooks.Any() ? Math.Round(allBooks.Average(b => b.PageCount), 1) : 0,
                OverallTotalBookPages = allBooks.Sum(b => b.PageCount),
                MaxBookPages = allBooks.Any() ? allBooks.Max(b => b.PageCount) : 0,
                MinBookPages = allBooks.Any() ? allBooks.Min(b => b.PageCount) : 0,
                AverageLoanDurationDays = _loans.Any() ? Math.Round(_loans.Average(l => l.PlannedLoanDays), 1) : 0,
                CategoryBreakdown = categoryStats,
                GenreMetrics = genreMetrics,
                ReaderActivity = readerActivity,
                MostBorrowedItems = popularItems
            };
        }

        public string FormatReportAsText(LibraryAnalyticsReport report)
        {
            Guard.AgainstNull(report, nameof(report));

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=========================================================================");
            sb.AppendLine("              КОМПЛЕКСНИЙ АНАЛІТИЧНИЙ ЗВІТ БІБЛІОТЕЧНОГО ФОНДУ           ");
            sb.AppendLine($"              Дата формування: {report.GeneratedAt:dd.MM.yyyy HH:mm:ss}                   ");
            sb.AppendLine("=========================================================================");

            sb.AppendLine("\n[1. ЗАГАЛЬНІ АГРЕГОВАНІ ПОКАЗНИКИ СИСТЕМИ]");
            sb.AppendLine($"  • Загальна кількість одиниць у каталозі: {report.TotalCatalogItems}");
            sb.AppendLine($"  • Зареєстровано читачів:                 {report.TotalRegisteredReaders}");
            sb.AppendLine($"  • Всього оформлено операцій видачі:      {report.TotalLoanOperations}");
            sb.AppendLine($"  • Середня тривалість видачі (днів):      {report.AverageLoanDurationDays}");
            sb.AppendLine($"  • Сумарний обсяг книжкового фонду:       {report.OverallTotalBookPages} стор.");
            sb.AppendLine($"  • Середній обсяг книги:                  {report.OverallAverageBookPages} стор. (мін: {report.MinBookPages}, макс: {report.MaxBookPages})");

            sb.AppendLine("\n[2. ГРУПУВАННЯ ФОНДУ ЗА КАТЕГОРІЯМИ ВИДАНЬ]");
            sb.AppendLine($"  {"Категорія",-15} | {"Всього",-8} | {"Доступно",-10} | {"Видано",-8} | {"Доступність (%)",-15}");
            sb.AppendLine($"  {new string('-', 66)}");
            foreach (var cat in report.CategoryBreakdown)
            {
                sb.AppendLine($"  {cat.CategoryName,-15} | {cat.TotalCount,-8} | {cat.AvailableCount,-10} | {cat.BorrowedCount,-8} | {cat.AvailabilityRatePercent,13:F1}%");
            }

            sb.AppendLine("\n[3. АНАЛІЗ КНИЖКОВОГО ФОНДУ ЗА ЖАНРАМИ (КІЛЬКІСТЬ ТА ОБСЯГ СТОРІНОК)]");
            sb.AppendLine($"  {"Жанр",-24} | {"Книг",-6} | {"Сума стор.",-11} | {"Середнє",-9} | {"Мін",-6} | {"Макс",-6}");
            sb.AppendLine($"  {new string('-', 73)}");
            foreach (var genre in report.GenreMetrics)
            {
                sb.AppendLine($"  {genre.Genre,-24} | {genre.BooksCount,-6} | {genre.TotalPages,-11} | {genre.AveragePages,-9:F1} | {genre.MinPages,-6} | {genre.MaxPages,-6}");
            }

            sb.AppendLine("\n[4. АКТИВНІСТЬ ЧИТАЧІВ (ГРУПУВАННЯ ЗА ЧИТАЦЬКИМ КВИТКОМ)]");
            sb.AppendLine($"  {"ПІБ читача",-24} | {"Квиток",-14} | {"Всього",-7} | {"Активні",-8} | {"Закриті",-8} | {"Сер. термін",-11}");
            sb.AppendLine($"  {new string('-', 83)}");
            foreach (var reader in report.ReaderActivity)
            {
                sb.AppendLine($"  {reader.ReaderFullName,-24} | {reader.TicketNumber,-14} | {reader.TotalLoansCount,-7} | {reader.ActiveLoansCount,-8} | {reader.ClosedLoansCount,-8} | {reader.AverageLoanDays,8:F1} дн.");
            }

            sb.AppendLine("\n[5. РЕЙТИНГ ПОПУЛЯРНОСТІ ВИДАНЬ ЗА КІЛЬКІСТЮ ВИДАЧ]");
            sb.AppendLine($"  {"Назва видання",-32} | {"Тип",-10} | {"Видач",-7} | {"Поточний статус",-15}");
            sb.AppendLine($"  {new string('-', 72)}");
            foreach (var item in report.MostBorrowedItems)
            {
                sb.AppendLine($"  {item.Title,-32} | {item.Category,-10} | {item.TimesBorrowed,-7} | {item.CurrentStatus,-15}");
            }

            sb.AppendLine("=========================================================================");
            return sb.ToString();
        }

        public void SaveReportToFile(LibraryAnalyticsReport report, string filePath)
        {
            Guard.AgainstNull(report, nameof(report));
            Guard.AgainstNullOrWhiteSpace(filePath, nameof(filePath));

            string fullPath = Path.GetFullPath(filePath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string formattedText = FormatReportAsText(report);
            File.WriteAllText(fullPath, formattedText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            IEntityContainer<LibraryItem> items = new LibraryContainer<LibraryItem>();
            IEntityContainer<Reader> readers = new LibraryContainer<Reader>();
            IEntityContainer<LoanRecord> loans = new LibraryContainer<LoanRecord>();

            Book b1 = new Book("Чистий код", 2008, "Роберт Мартін", "Інженерія ПЗ", 464);
            Book b2 = new Book("Чиста архітектура", 2017, "Роберт Мартін", "Інженерія ПЗ", 432);
            Book b3 = new Book("CLR via C#", 2012, "Джеффрі Ріхтер", "Мови програмування", 896);
            Book b4 = new Book("C# у глибину", 2019, "Джон Скіт", "Мови програмування", 528);
            Book b5 = new Book("Проєктування систем", 2017, "Мартін Клеппман", "Розподілені системи", 616);
            Book b6 = new Book("Алгоритми. Побудова та аналіз", 2022, "Томас Кормен", "Алгоритми", 1312);

            Magazine m1 = new Magazine("IEEE Software", 2026, 2, "IEEE Computer Society");
            Magazine m2 = new Magazine("Communications of the ACM", 2026, 4, "ACM");
            Magazine m3 = new Magazine("National Geographic", 2026, 5, "National Geographic Partners");

            items.Add(b1);
            items.Add(b2);
            items.Add(b3);
            items.Add(b4);
            items.Add(b5);
            items.Add(b6);
            items.Add(m1);
            items.Add(m2);
            items.Add(m3);

            Reader r1 = new Reader("Олександр Коваленко");
            Reader r2 = new Reader("Марія Бондаренко");
            Reader r3 = new Reader("Дмитро Мельник");

            readers.Add(r1);
            readers.Add(r2);
            readers.Add(r3);

            LoanRecord l1 = new LoanRecord(b1.Id, r1.Id, 14);
            b1.MarkAsBorrowed();
            l1.Close();
            b1.MarkAsReturned();
            loans.Add(l1);

            LoanRecord l2 = new LoanRecord(b1.Id, r2.Id, 21);
            b1.MarkAsBorrowed();
            loans.Add(l2);

            LoanRecord l3 = new LoanRecord(b3.Id, r1.Id, 30);
            b3.MarkAsBorrowed();
            loans.Add(l3);

            LoanRecord l4 = new LoanRecord(b5.Id, r1.Id, 14);
            b5.MarkAsBorrowed();
            l4.Close();
            b5.MarkAsReturned();
            loans.Add(l4);

            LoanRecord l5 = new LoanRecord(m1.Id, r2.Id, 7);
            m1.MarkAsBorrowed();
            loans.Add(l5);

            LibraryAnalyticsService analyticsService = new LibraryAnalyticsService(items, readers, loans);
            LibraryAnalyticsReport report = analyticsService.BuildComprehensiveReport();

            string reportText = analyticsService.FormatReportAsText(report);
            Console.WriteLine(reportText);

            string reportFilePath = Path.Combine(Path.GetTempPath(), $"library_analytics_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            try
            {
                analyticsService.SaveReportToFile(report, reportFilePath);
                Console.WriteLine($"Звіт успішно збережено у файл: {reportFilePath}");
                Console.WriteLine($"Розмір збереженого файлу: {new FileInfo(reportFilePath).Length} байт.");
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