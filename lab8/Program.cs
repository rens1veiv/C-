using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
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
        public int PublicationYear { get; }
        public int PageCount { get; }
        public string IsbnCode { get; }

        public Book(string title, string author, int publicationYear, int pageCount, string isbnCode)
        {
            Guard.AgainstNullOrWhiteSpace(title, nameof(title));
            Guard.AgainstNullOrWhiteSpace(author, nameof(author));
            Guard.AgainstOutOfRange(publicationYear, 1450, DateTime.Now.Year, nameof(PublicationYear));
            Guard.AgainstNonPositive(pageCount, nameof(pageCount));
            Guard.AgainstNullOrWhiteSpace(isbnCode, nameof(isbnCode));

            Title = title;
            Author = author;
            PublicationYear = publicationYear;
            PageCount = pageCount;
            IsbnCode = isbnCode;
        }
    }

    public class CatalogAuditItemResult
    {
        public Guid BookId { get; set; }
        public string BookTitle { get; set; }
        public string IsbnCode { get; set; }
        public bool IsValid { get; set; }
        public string StatusDetails { get; set; }
        public int WorkerThreadId { get; set; }
        public DateTime ProcessedAt { get; set; }
    }

    public class BatchAuditSummary
    {
        public int TotalItemsRequested { get; set; }
        public int ProcessedItemsCount { get; set; }
        public int ValidItemsCount { get; set; }
        public int InvalidItemsCount { get; set; }
        public int CancelledItemsCount { get; set; }
        public bool WasCancelled { get; set; }
        public long ElapsedMilliseconds { get; set; }
        public IReadOnlyList<CatalogAuditItemResult> ProcessedResults { get; set; }
    }

    public class ParallelCatalogAuditService
    {
        private readonly int _maxDegreeOfParallelism;

        public ParallelCatalogAuditService(int maxDegreeOfParallelism = 4)
        {
            Guard.AgainstNonPositive(maxDegreeOfParallelism, nameof(maxDegreeOfParallelism));
            _maxDegreeOfParallelism = maxDegreeOfParallelism;
        }

        public async Task<BatchAuditSummary> RunBatchAuditAsync(
            IReadOnlyList<Book> books,
            Action<CatalogAuditItemResult, int, int> onItemProcessed,
            CancellationToken cancellationToken)
        {
            Guard.AgainstNull(books, nameof(books));

            Stopwatch stopwatch = Stopwatch.StartNew();
            ConcurrentBag<CatalogAuditItemResult> resultsBag = new ConcurrentBag<CatalogAuditItemResult>();
            int processedCounter = 0;
            bool wasCancelled = false;

            using SemaphoreSlim concurrencyLimiter = new SemaphoreSlim(_maxDegreeOfParallelism, _maxDegreeOfParallelism);

            List<Task> auditTasks = new List<Task>(books.Count);

            foreach (Book book in books)
            {
                auditTasks.Add(Task.Run(async () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    await concurrencyLimiter.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        CatalogAuditItemResult itemResult = await AuditSingleBookAsync(book, cancellationToken)
                            .ConfigureAwait(false);

                        resultsBag.Add(itemResult);
                        int currentCount = Interlocked.Increment(ref processedCounter);

                        onItemProcessed?.Invoke(itemResult, currentCount, books.Count);
                    }
                    finally
                    {
                        concurrencyLimiter.Release();
                    }
                }, cancellationToken));
            }

            try
            {
                await Task.WhenAll(auditTasks).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
            }

            stopwatch.Stop();

            List<CatalogAuditItemResult> orderedResults = resultsBag
                .OrderBy(r => r.ProcessedAt)
                .ToList();

            return new BatchAuditSummary
            {
                TotalItemsRequested = books.Count,
                ProcessedItemsCount = orderedResults.Count,
                ValidItemsCount = orderedResults.Count(r => r.IsValid),
                InvalidItemsCount = orderedResults.Count(r => !r.IsValid),
                CancelledItemsCount = books.Count - orderedResults.Count,
                WasCancelled = wasCancelled,
                ElapsedMilliseconds = stopwatch.ElapsedMilliseconds,
                ProcessedResults = orderedResults
            };
        }

        private async Task<CatalogAuditItemResult> AuditSingleBookAsync(Book book, CancellationToken cancellationToken)
        {
            await Task.Delay(180, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            bool isIsbnValid = ValidateIsbn13Format(book.IsbnCode);
            bool isVolumeNormal = book.PageCount >= 20 && book.PageCount <= 3000;

            bool isValid = isIsbnValid && isVolumeNormal;
            string details = isValid
                ? "Каталожну картку та ISBN-13 підтверджено"
                : (!isIsbnValid ? $"Некоректний формат ISBN ({book.IsbnCode})" : $"Аномальний обсяг сторінок ({book.PageCount})");

            return new CatalogAuditItemResult
            {
                BookId = book.Id,
                BookTitle = book.Title,
                IsbnCode = book.IsbnCode,
                IsValid = isValid,
                StatusDetails = details,
                WorkerThreadId = Environment.CurrentManagedThreadId,
                ProcessedAt = DateTime.Now
            };
        }

        private static bool ValidateIsbn13Format(string isbn)
        {
            string digitsOnly = new string(isbn.Where(char.IsDigit).ToArray());
            return digitsOnly.Length == 13 && (digitsOnly.StartsWith("978") || digitsOnly.StartsWith("979"));
        }
    }

    class Program
    {
        private static readonly object ConsoleLock = new object();

        static async Task Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            List<Book> catalogBatch = CreateSampleCatalogBatch(20);
            ParallelCatalogAuditService auditService = new ParallelCatalogAuditService(maxDegreeOfParallelism: 4);

            Console.WriteLine("=== СЦЕНАРІЙ 1: ПОВНА ПАРАЛЕЛЬНА ПАКЕТНА ОБРОБКА КАТАЛОГУ ===");
            using (CancellationTokenSource fullRunCts = new CancellationTokenSource())
            {
                BatchAuditSummary fullSummary = await auditService.RunBatchAuditAsync(
                    catalogBatch,
                    PrintIntermediateProgress,
                    fullRunCts.Token);

                PrintSummary(fullSummary);
            }

            Console.WriteLine("\n=== СЦЕНАРІЙ 2: ПАРАЛЕЛЬНА ОБРОБКА З КОНТРОЛЬОВАНИМ СКАСУВАННЯМ (CancellationToken) ===");
            Console.WriteLine("Запуск пакета з 20 книг; автоматичний сигнал скасування буде подано через 420 мс...\n");

            using (CancellationTokenSource cancelRunCts = new CancellationTokenSource())
            {
                cancelRunCts.CancelAfter(TimeSpan.FromMilliseconds(420));

                BatchAuditSummary cancelledSummary = await auditService.RunBatchAuditAsync(
                    catalogBatch,
                    PrintIntermediateProgress,
                    cancelRunCts.Token);

                PrintSummary(cancelledSummary);
            }

            Console.WriteLine("\nПрограма успішно завершила роботу в штатному режимі без аварійних винятків.");
        }

        private static void PrintIntermediateProgress(CatalogAuditItemResult result, int current, int total)
        {
            lock (ConsoleLock)
            {
                string mark = result.IsValid ? "OK" : "WARN";
                Console.WriteLine(
                    $"  [{current,2}/{total}] [Потік #{result.WorkerThreadId,2}] [{mark,-4}] \"{result.BookTitle}\" -> {result.StatusDetails}");
            }
        }

        private static void PrintSummary(BatchAuditSummary summary)
        {
            Console.WriteLine("\n--- Підсумок пакетної операції ---");
            Console.WriteLine($"  Статус виконання:        {(summary.WasCancelled ? "ПЕРЕРВАНО ЗА СИГНАЛОМ СКАСУВАННЯ" : "ЗАВЕРШЕНО ПОВНІСТЮ")}");
            Console.WriteLine($"  Всього у пакеті:         {summary.TotalItemsRequested}");
            Console.WriteLine($"  Успішно оброблено:       {summary.ProcessedItemsCount} (валідних: {summary.ValidItemsCount}, з зауваженнями: {summary.InvalidItemsCount})");
            Console.WriteLine($"  Скасовано до виконання:  {summary.CancelledItemsCount}");
            Console.WriteLine($"  Загальний час:           {summary.ElapsedMilliseconds} мс");
        }

        private static List<Book> CreateSampleCatalogBatch(int count)
        {
            List<Book> list = new List<Book>(count);
            for (int i = 1; i <= count; i++)
            {
                string isbn = (i % 6 == 0)
                    ? $"123-INVALID-{i:D2}"
                    : $"978-966-01-{1000 + i:D4}-{(i % 9)}";

                list.Add(new Book(
                    title: $"Видання каталогу №{i:D2}",
                    author: $"Автор #{(i % 5) + 1}",
                    publicationYear: 2010 + (i % 16),
                    pageCount: 150 + i * 25,
                    isbnCode: isbn));
            }
            return list;
        }
    }
}