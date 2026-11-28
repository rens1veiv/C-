using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryDomainModel
{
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
                throw new ArgumentException("Значення не може бути порожнім або складатися лише з пробілів.", paramName);
        }

        public static void AgainstNonPositive(int value, string paramName)
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(paramName, "Значення має бути більшим за нуль.");
        }

        public static void AgainstOutOfRange(int value, int min, int max, string paramName)
        {
            if (value < min || value > max)
                throw new ArgumentOutOfRangeException(paramName, $"Значення має бути в межах від {min} до {max}.");
        }

        public static void AgainstNull<T>(T value, string paramName) where T : class
        {
            if (value is null)
                throw new ArgumentNullException(paramName, "Об'єкт не може дорівнювати null.");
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
            set => _isAvailable = value;
        }

        protected LibraryItem(string title, int publicationYear)
        {
            Title = title;
            PublicationYear = publicationYear;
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
                throw new InvalidOperationException($"Сутність із Id {entity.Id} вже існує в репозиторії.");

            _storage.Add(entity);
        }

        public T GetById(Guid id)
        {
            return _storage.FirstOrDefault(e => e.Id == id);
        }

        public IReadOnlyList<T> GetAll()
        {
            return _storage.AsReadOnly();
        }

        public IEnumerable<T> Find(Func<T, bool> predicate)
        {
            Guard.AgainstNull(predicate, nameof(predicate));
            return _storage.Where(predicate);
        }

        public bool Remove(Guid id)
        {
            T entity = GetById(id);
            if (entity is null)
                return false;

            return _storage.Remove(entity);
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            Repository<LibraryItem> itemRepository = new Repository<LibraryItem>();
            Repository<Reader> readerRepository = new Repository<Reader>();

            Book book1 = new Book("Чистий код", 2008, "Роберт Мартін", 464);
            Magazine mag1 = new Magazine("National Geographic", 2025, 11, "National Geographic Partners");
            Book book2 = new Book("Кобзар", 1840, "Тарас Шевченко", 720) { IsAvailable = false };

            itemRepository.Add(book1);
            itemRepository.Add(mag1);
            itemRepository.Add(book2);

            Reader reader1 = new Reader("Олександр Коваленко", 1);
            Reader reader2 = new Reader("Марія Бондаренко", 2);

            readerRepository.Add(reader1);
            readerRepository.Add(reader2);

            Console.WriteLine($"Зареєстровано читачів: {readerRepository.Count}");
            foreach (Reader r in readerRepository.GetAll())
            {
                Console.WriteLine(r.GetReaderInfo());
            }

            Console.WriteLine(new string('-', 70));

            Console.WriteLine($"Усі видання в каталозі ({itemRepository.Count}):");
            foreach (LibraryItem item in itemRepository.GetAll())
            {
                Console.WriteLine(item.GetInfo());
            }

            Console.WriteLine(new string('-', 70));

            LibraryItem foundItem = itemRepository.GetById(book1.Id);
            Console.WriteLine($"Пошук за Id ({book1.Id.ToString().Substring(0, 8)}): {foundItem?.Title}");

            Console.WriteLine("Доступні для видачі екземпляри:");
            foreach (LibraryItem available in itemRepository.Find(i => i.IsAvailable))
            {
                Console.WriteLine($" - {available.Title}");
            }

            itemRepository.Remove(mag1.Id);
            Console.WriteLine($"Після видалення журналу залишилось видань: {itemRepository.Count}");
        }
    }
}