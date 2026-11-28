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

    public interface IEntityContainer<T> : IEnumerable<T> where T : Entity
    {
        int Count { get; }
        int Capacity { get; }
        T this[int index] { get; }
        void Add(T entity);
        bool Contains(Guid id);
        T FindById(Guid id);
        T FindFirst(Predicate<T> criteria);
        LibraryContainer<T> Filter(Predicate<T> criteria);
        bool Remove(Guid id);
        void Clear();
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

        public string GetReaderInfo()
        {
            return $"[{Id.ToString().Substring(0, 8)}] {FullName} | Квиток: {TicketNumber}";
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

    public class LibraryContainer<T> : IEntityContainer<T> where T : Entity
    {
        private T[] _buffer;
        private int _count;
        private int _version;

        public int Count => _count;
        public int Capacity => _buffer.Length;

        public T this[int index]
        {
            get
            {
                if (index < 0 || index >= _count)
                    throw new ArgumentOutOfRangeException(nameof(index), $"Індекс {index} виходить за межі діапазону [0..{_count - 1}].");

                return _buffer[index];
            }
        }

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

            if (Contains(entity.Id))
                throw new LibraryOperationException(entity.Id, $"Сутність із Id {entity.Id} вже міститься у контейнері.");

            EnsureCapacity(_count + 1);
            _buffer[_count++] = entity;
            _version++;
        }

        public bool Contains(Guid id)
        {
            return FindById(id) != null;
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

        public T FindFirst(Predicate<T> criteria)
        {
            Guard.AgainstNull(criteria, nameof(criteria));

            for (int i = 0; i < _count; i++)
            {
                if (criteria(_buffer[i]))
                    return _buffer[i];
            }
            return null;
        }

        public LibraryContainer<T> Filter(Predicate<T> criteria)
        {
            Guard.AgainstNull(criteria, nameof(criteria));

            LibraryContainer<T> filteredContainer = new LibraryContainer<T>(4);
            for (int i = 0; i < _count; i++)
            {
                if (criteria(_buffer[i]))
                {
                    filteredContainer.Add(_buffer[i]);
                }
            }
            return filteredContainer;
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

        public void Clear()
        {
            Array.Clear(_buffer, 0, _count);
            _count = 0;
            _version++;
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

        private void EnsureCapacity(int requiredCount)
        {
            if (requiredCount <= _buffer.Length)
                return;

            int newCapacity = _buffer.Length * 2;
            T[] expandedBuffer = new T[newCapacity];
            Array.Copy(_buffer, expandedBuffer, _count);
            _buffer = expandedBuffer;
        }
    }

    public class LibraryCatalogService
    {
        private readonly IEntityContainer<LibraryItem> _itemsContainer;
        private readonly IEntityContainer<Reader> _readersContainer;
        private readonly IEntityContainer<LoanRecord> _loansContainer;

        public LibraryCatalogService(
            IEntityContainer<LibraryItem> itemsContainer,
            IEntityContainer<Reader> readersContainer,
            IEntityContainer<LoanRecord> loansContainer)
        {
            Guard.AgainstNull(itemsContainer, nameof(itemsContainer));
            Guard.AgainstNull(readersContainer, nameof(readersContainer));
            Guard.AgainstNull(loansContainer, nameof(loansContainer));

            _itemsContainer = itemsContainer;
            _readersContainer = readersContainer;
            _loansContainer = loansContainer;
        }

        public void RegisterItem(LibraryItem item)
        {
            _itemsContainer.Add(item);
        }

        public void RegisterReader(Reader reader)
        {
            _readersContainer.Add(reader);
        }

        public Result<LoanRecord> IssueItem(Guid itemId, Guid readerId, int loanDays = 14)
        {
            LibraryItem item = _itemsContainer.FindById(itemId);
            if (item is null)
                return Result<LoanRecord>.Failure($"Видання з Id {itemId} не знайдено.");

            Reader reader = _readersContainer.FindById(readerId);
            if (reader is null)
                return Result<LoanRecord>.Failure($"Читача з Id {readerId} не знайдено.");

            if (!item.IsAvailable)
                return Result<LoanRecord>.Failure($"Видання \"{item.Title}\" вже видано.");

            LoanRecord loan = new LoanRecord(item.Id, reader.Id, loanDays);
            item.MarkAsBorrowed();
            _loansContainer.Add(loan);

            return Result<LoanRecord>.Success(loan);
        }

        public LibraryContainer<LibraryItem> GetAvailableItems()
        {
            return _itemsContainer.Filter(item => item.IsAvailable);
        }

        public LibraryContainer<LibraryItem> SearchItemsByKeyword(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return new LibraryContainer<LibraryItem>(1);

            string trimmed = keyword.Trim();
            return _itemsContainer.Filter(item =>
                item.Title.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                (item is Book b && b.Author.Contains(trimmed, StringComparison.OrdinalIgnoreCase)));
        }

        public LibraryContainer<LibraryItem> GetItemsBorrowedByReader(Guid readerId)
        {
            LibraryContainer<LoanRecord> activeReaderLoans = _loansContainer.Filter(
                loan => loan.ReaderId == readerId && !loan.IsClosed);

            LibraryContainer<LibraryItem> resultItems = new LibraryContainer<LibraryItem>();
            foreach (LoanRecord loan in activeReaderLoans)
            {
                LibraryItem item = _itemsContainer.FindById(loan.ItemId);
                if (item != null)
                {
                    resultItems.Add(item);
                }
            }

            return resultItems;
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            IEntityContainer<LibraryItem> itemStorage = new LibraryContainer<LibraryItem>(initialCapacity: 2);
            IEntityContainer<Reader> readerStorage = new LibraryContainer<Reader>(initialCapacity: 2);
            IEntityContainer<LoanRecord> loanStorage = new LibraryContainer<LoanRecord>(initialCapacity: 2);

            LibraryCatalogService service = new LibraryCatalogService(itemStorage, readerStorage, loanStorage);

            Console.WriteLine("=== 1. НАПОВНЕННЯ ВЛАСНОГО КОНТЕЙНЕРА ТА ДИНАМІЧНЕ РОЗШИРЕННЯ БУФЕРА ===");
            Book book1 = new Book("Чистий код", 2008, "Роберт Мартін", 464);
            Book book2 = new Book("Чиста архітектура", 2017, "Роберт Мартін", 432);
            Book book3 = new Book("CLR via C#", 2012, "Джеффрі Ріхтер", 896);
            Magazine mag1 = new Magazine("National Geographic", 2026, 5, "National Geographic Partners");
            Magazine mag2 = new Magazine("Forbes Україна", 2026, 2, "УЯВИ!");

            service.RegisterItem(book1);
            service.RegisterItem(book2);
            service.RegisterItem(book3);
            service.RegisterItem(mag1);
            service.RegisterItem(mag2);

            Console.WriteLine($"Кількість елементів у контейнері фонду: {itemStorage.Count}, поточна ємність масиву: {itemStorage.Capacity}");

            Reader reader1 = new Reader("Олександр Коваленко");
            Reader reader2 = new Reader("Марія Бондаренко");
            service.RegisterReader(reader1);
            service.RegisterReader(reader2);

            Console.WriteLine("\n=== 2. ПЕРЕБІР УСІХ ЕЛЕМЕНТІВ КОНТЕЙНЕРА ЧЕРЕЗ FOREACH ===");
            foreach (LibraryItem item in itemStorage)
            {
                Console.WriteLine($" - {item.GetInfo()}");
            }

            Console.WriteLine("\n=== 3. ПОШУК ТА ФІЛЬТРАЦІЯ У КОНТЕЙНЕРІ ===");
            LibraryItem foundById = itemStorage.FindById(book3.Id);
            Console.WriteLine($"Пошук за Id ({book3.Id.ToString().Substring(0, 8)}): {foundById?.GetInfo()}");

            LibraryContainer<LibraryItem> martinBooks = service.SearchItemsByKeyword("Мартін");
            Console.WriteLine($"\nРезультати фільтрації за ключовим словом 'Мартін' (знайдено: {martinBooks.Count}):");
            foreach (LibraryItem item in martinBooks)
            {
                Console.WriteLine($" - {item.GetInfo()}");
            }

            Console.WriteLine("\n=== 4. БІЗНЕС-СЦЕНАРІЙ ВИДАЧІ ТА ОТРИМАННЯ ПРОМІЖНОГО КОНТЕЙНЕРА ===");
            service.IssueItem(book1.Id, reader1.Id, 14);
            service.IssueItem(mag1.Id, reader1.Id, 7);
            service.IssueItem(book3.Id, reader2.Id, 21);

            LibraryContainer<LibraryItem> reader1Items = service.GetItemsBorrowedByReader(reader1.Id);
            Console.WriteLine($"Видання на руках у читача {reader1.FullName} (кількість: {reader1Items.Count}):");
            foreach (LibraryItem item in reader1Items)
            {
                Console.WriteLine($" - {item.GetInfo()}");
            }

            LibraryContainer<LibraryItem> availableItems = service.GetAvailableItems();
            Console.WriteLine($"\nДоступні для видачі екземпляри у фонді (кількість: {availableItems.Count}):");
            foreach (LibraryItem item in availableItems)
            {
                Console.WriteLine($" - {item.GetInfo()}");
            }
        }
    }
}