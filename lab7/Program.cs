using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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

    public class Book : Entity
    {
        public string Title { get; }
        public string Author { get; }
        public int TotalCopies { get; }
        public int AvailableCopies { get; set; }

        public Book(string title, string author, int totalCopies)
        {
            Guard.AgainstNullOrWhiteSpace(title, nameof(title));
            Guard.AgainstNullOrWhiteSpace(author, nameof(author));
            Guard.AgainstNonPositive(totalCopies, nameof(totalCopies));

            Title = title;
            Author = author;
            TotalCopies = totalCopies;
            AvailableCopies = totalCopies;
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
        public Guid BookId { get; }
        public Guid ReaderId { get; }
        public DateTime BorrowedAt { get; }

        public LoanRecord(Guid bookId, Guid readerId)
        {
            BookId = bookId;
            ReaderId = readerId;
            BorrowedAt = DateTime.Now;
        }
    }

    public interface ILibraryConcurrencyService
    {
        string ModeName { get; }
        int TotalIssuedCounter { get; }
        int RecordedLoansCount { get; }
        int RemainingCopies { get; }
        Result<LoanRecord> TryIssueBookCopy(Guid readerId);
        void ResetState(int initialCopies);
    }

    public class UnsafeLibraryConcurrencyService : ILibraryConcurrencyService
    {
        private Book _sharedBook;
        private readonly List<LoanRecord> _loanJournal = new List<LoanRecord>();
        private int _totalIssuedCounter;

        public string ModeName => "Несинхронізований режим (Race Condition)";
        public int TotalIssuedCounter => _totalIssuedCounter;
        public int RecordedLoansCount => _loanJournal.Count;
        public int RemainingCopies => _sharedBook.AvailableCopies;

        public UnsafeLibraryConcurrencyService(string bookTitle, string author, int initialCopies)
        {
            _sharedBook = new Book(bookTitle, author, initialCopies);
        }

        public void ResetState(int initialCopies)
        {
            _sharedBook = new Book(_sharedBook.Title, _sharedBook.Author, initialCopies);
            _loanJournal.Clear();
            _totalIssuedCounter = 0;
        }

        public Result<LoanRecord> TryIssueBookCopy(Guid readerId)
        {
            if (_sharedBook.AvailableCopies <= 0)
            {
                return Result<LoanRecord>.Failure("Вільних примірників немає.");
            }

            int currentAvailable = _sharedBook.AvailableCopies;
            Thread.SpinWait(500);
            _sharedBook.AvailableCopies = currentAvailable - 1;

            int currentCounter = _totalIssuedCounter;
            Thread.SpinWait(300);
            _totalIssuedCounter = currentCounter + 1;

            LoanRecord record = new LoanRecord(_sharedBook.Id, readerId);
            _loanJournal.Add(record);

            return Result<LoanRecord>.Success(record);
        }
    }

    public class ThreadSafeLibraryConcurrencyService : ILibraryConcurrencyService
    {
        private readonly object _syncRoot = new object();
        private Book _sharedBook;
        private readonly List<LoanRecord> _loanJournal = new List<LoanRecord>();
        private int _totalIssuedCounter;

        public string ModeName => "Потокобезпечний режим (lock + інваріанти)";

        public int TotalIssuedCounter
        {
            get
            {
                lock (_syncRoot)
                {
                    return _totalIssuedCounter;
                }
            }
        }

        public int RecordedLoansCount
        {
            get
            {
                lock (_syncRoot)
                {
                    return _loanJournal.Count;
                }
            }
        }

        public int RemainingCopies
        {
            get
            {
                lock (_syncRoot)
                {
                    return _sharedBook.AvailableCopies;
                }
            }
        }

        public ThreadSafeLibraryConcurrencyService(string bookTitle, string author, int initialCopies)
        {
            _sharedBook = new Book(bookTitle, author, initialCopies);
        }

        public void ResetState(int initialCopies)
        {
            lock (_syncRoot)
            {
                _sharedBook = new Book(_sharedBook.Title, _sharedBook.Author, initialCopies);
                _loanJournal.Clear();
                _totalIssuedCounter = 0;
            }
        }

        public Result<LoanRecord> TryIssueBookCopy(Guid readerId)
        {
            lock (_syncRoot)
            {
                if (_sharedBook.AvailableCopies <= 0)
                {
                    return Result<LoanRecord>.Failure("Вільних примірників немає.");
                }

                int currentAvailable = _sharedBook.AvailableCopies;
                Thread.SpinWait(500);
                _sharedBook.AvailableCopies = currentAvailable - 1;

                int currentCounter = _totalIssuedCounter;
                Thread.SpinWait(300);
                _totalIssuedCounter = currentCounter + 1;

                LoanRecord record = new LoanRecord(_sharedBook.Id, readerId);
                _loanJournal.Add(record);

                return Result<LoanRecord>.Success(record);
            }
        }
    }

    public class ConcurrencySimulationResult
    {
        public string ModeName { get; set; }
        public int InitialCopies { get; set; }
        public int ConcurrentRequests { get; set; }
        public int SuccessfulResponses { get; set; }
        public int RejectedResponses { get; set; }
        public int FinalRemainingCopies { get; set; }
        public int FinalIssuedCounter { get; set; }
        public int JournalRecordsCount { get; set; }
        public int CollectionExceptionsCount { get; set; }
        public long ElapsedMilliseconds { get; set; }

        public bool IsConsistent =>
            SuccessfulResponses == InitialCopies &&
            FinalRemainingCopies == 0 &&
            FinalIssuedCounter == InitialCopies &&
            JournalRecordsCount == InitialCopies &&
            CollectionExceptionsCount == 0;
    }

    public static class ConcurrencyBenchmarkRunner
    {
        public static ConcurrencySimulationResult RunScenario(
            ILibraryConcurrencyService service,
            IReadOnlyList<Reader> readers,
            int initialCopies)
        {
            service.ResetState(initialCopies);

            int totalRequests = readers.Count;
            int successResponses = 0;
            int rejectedResponses = 0;
            int collectionExceptions = 0;

            using ManualResetEventSlim startGate = new ManualResetEventSlim(false);
            Task[] tasks = new Task[totalRequests];

            var watch = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < totalRequests; i++)
            {
                Guid readerId = readers[i].Id;
                tasks[i] = Task.Run(() =>
                {
                    startGate.Wait();
                    try
                    {
                        Result<LoanRecord> res = service.TryIssueBookCopy(readerId);
                        if (res.IsSuccess)
                            Interlocked.Increment(ref successResponses);
                        else
                            Interlocked.Increment(ref rejectedResponses);
                    }
                    catch (Exception)
                    {
                        Interlocked.Increment(ref collectionExceptions);
                    }
                });
            }

            startGate.Set();
            Task.WaitAll(tasks);
            watch.Stop();

            return new ConcurrencySimulationResult
            {
                ModeName = service.ModeName,
                InitialCopies = initialCopies,
                ConcurrentRequests = totalRequests,
                SuccessfulResponses = successResponses,
                RejectedResponses = rejectedResponses,
                FinalRemainingCopies = service.RemainingCopies,
                FinalIssuedCounter = service.TotalIssuedCounter,
                JournalRecordsCount = service.RecordedLoansCount,
                CollectionExceptionsCount = collectionExceptions,
                ElapsedMilliseconds = watch.ElapsedMilliseconds
            };
        }

        public static string BuildComparisonReport(
            ConcurrencySimulationResult unsafeResult,
            ConcurrencySimulationResult safeResult)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("===================================================================================");
            sb.AppendLine("         ЗВІТ ПРО МОДЕЛЮВАННЯ КОНКУРЕНТНОГО ДОСТУПУ ДО СПІЛЬНИХ ДАНИХ             ");
            sb.AppendLine($"         Дата проведення експерименту: {DateTime.Now:dd.MM.yyyy HH:mm:ss}                     ");
            sb.AppendLine("===================================================================================");
            sb.AppendLine($"Параметри тесту: початковий запас примірників = {unsafeResult.InitialCopies}, одночасних запитів = {unsafeResult.ConcurrentRequests}");
            sb.AppendLine("-----------------------------------------------------------------------------------");
            sb.AppendLine($"{"Метрика / Показник",-38} | {"Очікувано",-10} | {"Без lock",-12} | {"З lock",-12}");
            sb.AppendLine("-----------------------------------------------------------------------------------");
            sb.AppendLine($"{"Успішних видач (відповідь клієнту)",-38} | {unsafeResult.InitialCopies,-10} | {unsafeResult.SuccessfulResponses,-12} | {safeResult.SuccessfulResponses,-12}");
            sb.AppendLine($"{"Відхилених запитів (немає в наявності)",-38} | {unsafeResult.ConcurrentRequests - unsafeResult.InitialCopies,-10} | {unsafeResult.RejectedResponses,-12} | {safeResult.RejectedResponses,-12}");
            sb.AppendLine($"{"Залишок примірників у фонді",-38} | {0,-10} | {unsafeResult.FinalRemainingCopies,-12} | {safeResult.FinalRemainingCopies,-12}");
            sb.AppendLine($"{"Значення лічильника виданих книг",-38} | {unsafeResult.InitialCopies,-10} | {unsafeResult.FinalIssuedCounter,-12} | {safeResult.FinalIssuedCounter,-12}");
            sb.AppendLine($"{"Фактичних записів у журналі видач",-38} | {unsafeResult.InitialCopies,-10} | {unsafeResult.JournalRecordsCount,-12} | {safeResult.JournalRecordsCount,-12}");
            sb.AppendLine($"{"Помилок пошкодження колекції (Exception)",-38} | {0,-10} | {unsafeResult.CollectionExceptionsCount,-12} | {safeResult.CollectionExceptionsCount,-12}");
            sb.AppendLine($"{"Час виконання (мс)",-38} | {"-",-10} | {unsafeResult.ElapsedMilliseconds,-12} | {safeResult.ElapsedMilliseconds,-12}");
            sb.AppendLine("-----------------------------------------------------------------------------------");
            sb.AppendLine($"Цілісність даних без синхронізації: {(unsafeResult.IsConsistent ? "ЗБЕРЕЖЕНО" : "ПОРУШЕНО (виявлено стан гонитви та втрату оновлень)")}");
            sb.AppendLine($"Цілісність даних із синхронізацією:  {(safeResult.IsConsistent ? "ГАРАНТОВАНО (усі інваріанти дотримано)" : "ПОРУШЕНО")}");
            sb.AppendLine("===================================================================================");
            return sb.ToString();
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            const int initialBookCopies = 15;
            const int concurrentReadersCount = 80;

            List<Reader> readers = Enumerable
                .Range(1, concurrentReadersCount)
                .Select(i => new Reader($"Читач #{i:D2}"))
                .ToList();

            ILibraryConcurrencyService unsafeService = new UnsafeLibraryConcurrencyService(
                "Чистий код",
                "Роберт Мартін",
                initialBookCopies);

            ILibraryConcurrencyService safeService = new ThreadSafeLibraryConcurrencyService(
                "Чистий код",
                "Роберт Мартін",
                initialBookCopies);

            Console.WriteLine("Запуск сценарію №1 (без синхронізації потоків)...");
            ConcurrencySimulationResult unsafeResult = ConcurrencyBenchmarkRunner.RunScenario(
                unsafeService,
                readers,
                initialBookCopies);

            Console.WriteLine("Запуск сценарію №2 (із синхронізацією через lock)...");
            ConcurrencySimulationResult safeResult = ConcurrencyBenchmarkRunner.RunScenario(
                safeService,
                readers,
                initialBookCopies);

            string report = ConcurrencyBenchmarkRunner.BuildComparisonReport(unsafeResult, safeResult);
            Console.WriteLine();
            Console.WriteLine(report);

            string reportPath = Path.Combine(Path.GetTempPath(), $"library_concurrency_report_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            try
            {
                File.WriteAllText(reportPath, report, new UTF8Encoding(true));
                Console.WriteLine($"Звіт зафіксовано у файлі: {reportPath}");
            }
            finally
            {
                if (File.Exists(reportPath))
                {
                    File.Delete(reportPath);
                }
            }
        }
    }
}