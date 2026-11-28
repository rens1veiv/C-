using System;
using System.Collections.Generic;

namespace LibraryDomainModel
{
    public abstract class Entity
    {
        private readonly Guid _id;

        public Guid Id => _id;

        protected Entity()
        {
            _id = Guid.NewGuid();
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
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Назва не може бути порожньою.");
                _title = value;
            }
        }

        public int PublicationYear
        {
            get => _publicationYear;
            set
            {
                if (value < 1450 || value > DateTime.Now.Year)
                    throw new ArgumentOutOfRangeException(nameof(value), "Некоректний рік видання.");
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
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Автор не може бути порожнім.");
                _author = value;
            }
        }

        public int PageCount
        {
            get => _pageCount;
            set
            {
                if (value <= 0)
                    throw new ArgumentOutOfRangeException(nameof(value), "Кількість сторінок має бути більшою за нуль.");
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
                if (value <= 0)
                    throw new ArgumentOutOfRangeException(nameof(value), "Номер випуску має бути додатним.");
                _issueNumber = value;
            }
        }

        public string Publisher
        {
            get => _publisher;
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Видавництво не може бути порожнім.");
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
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Ім'я читача не може бути порожнім.");
                _fullName = value;
            }
        }

        public string TicketNumber
        {
            get => _ticketNumber;
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Номер квитка не може бути порожнім.");
                _ticketNumber = value;
            }
        }

        public Reader(string fullName, string ticketNumber)
        {
            FullName = fullName;
            TicketNumber = ticketNumber;
        }

        public string GetReaderInfo()
        {
            return $"Читач [{Id.ToString().Substring(0, 8)}]: {FullName}, Квиток: {TicketNumber}";
        }
    }

    class Program
    {
        static void Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            Reader reader = new Reader("Олександр Коваленко", "LIB-2026-001");
            Console.WriteLine(reader.GetReaderInfo());
            Console.WriteLine(new string('-', 70));

            List<LibraryItem> catalog = new List<LibraryItem>
            {
                new Book("Чистий код", 2008, "Роберт Мартін", 464),
                new Magazine("National Geographic", 2025, 11, "National Geographic Partners"),
                new Book("Кобзар", 1840, "Тарас Шевченко", 720) { IsAvailable = false }
            };

            foreach (LibraryItem item in catalog)
            {
                Console.WriteLine(item.GetInfo());
            }
        }
    }
}