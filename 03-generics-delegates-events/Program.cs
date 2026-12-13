enum ShipmentStatus
{
    Created,
    InTransit,
    Arrived,
    Received
}

interface IShipment
{
    string TrackingNumber { get; }
    decimal WeightKg { get; }
    ShipmentStatus Status { get; set; }
}

class Parcel : IShipment
{
    public string TrackingNumber { get; }
    public decimal WeightKg { get; }
    public ShipmentStatus Status { get; set; }
    public string Recipient { get; }

    public Parcel(string trackingNumber, string recipient, decimal weightKg)
    {
        TrackingNumber = trackingNumber;
        Recipient = recipient;
        WeightKg = weightKg;
        Status = ShipmentStatus.Created;
    }
}

class StatusChangedEventArgs<T> : EventArgs
{
    public T Item { get; }
    public ShipmentStatus OldStatus { get; }
    public ShipmentStatus NewStatus { get; }

    public StatusChangedEventArgs(T item, ShipmentStatus oldStatus, ShipmentStatus newStatus)
    {
        Item = item;
        OldStatus = oldStatus;
        NewStatus = newStatus;
    }
}

class Tracker<T> where T : IShipment
{
    private readonly List<T> _items = new();

    private Func<T, decimal>? _tariff; // null: правило не задано

    public event EventHandler<StatusChangedEventArgs<T>>? StatusChanged;

    public int Count => _items.Count;

    public void SetTariff(Func<T, decimal>? tariff) => _tariff = tariff;

    public decimal GetCost(T item) => _tariff?.Invoke(item) ?? item.WeightKg * 40;

    public void Add(T item)
    {
        _items.Add(item);
    }

    public bool AdvanceStatus(string trackingNumber)
    {
        T? item = _items.Find(x => x.TrackingNumber == trackingNumber);

        if (item is null || item.Status == ShipmentStatus.Received)
        {
            return false;
        }

        ShipmentStatus oldStatus = item.Status;
        item.Status = (ShipmentStatus)((int)item.Status + 1);
        OnStatusChanged(new StatusChangedEventArgs<T>(item, oldStatus, item.Status));
        return true;
    }

    public List<T> FindAll(Func<T, bool> match)
    {
        var result = new List<T>();

        foreach (T item in _items)
        {
            if (match(item))
            {
                result.Add(item);
            }
        }

        return result;
    }

    public void ForEach(Action<T> action)
    {
        foreach (T item in _items)
        {
            action(item);
        }
    }

    protected virtual void OnStatusChanged(StatusChangedEventArgs<T> e) => StatusChanged?.Invoke(this, e);
}

class Program
{
    static void Main()
    {
        // === 1. Узагальнена колекція, заповнена наперед у коді ===
        var parcels = new Tracker<Parcel>();
        parcels.Add(new Parcel("UA-1001", "Олена", 2m));
        parcels.Add(new Parcel("UA-1002", "Андрій", 5.5m));
        parcels.Add(new Parcel("UA-1003", "Ірина", 0.8m));

        // === 2. Підписники на подію (після початкового заповнення, щоб не засмічувати вивід) ===
        var history = new List<string>();

        parcels.StatusChanged += SendSms;                     // підписник 1: іменований метод
        parcels.StatusChanged += (sender, e) =>               // підписник 2: лямбда із замиканням
            history.Add($"{DateTime.Now:HH:mm:ss} {e.Item.TrackingNumber}: {e.OldStatus} -> {e.NewStatus}");

        string tariffName = "стандартний";

        // === 3. Головний цикл меню ===
        bool isRunning = true;

        while (isRunning)
        {
            Console.WriteLine("\n=== Меню ===");
            Console.WriteLine("0. Вихід");
            Console.WriteLine("1. Додати посилку");
            Console.WriteLine("2. Показати посилки");
            Console.WriteLine("3. Оновити статус посилки");
            Console.WriteLine("4. Обрати тариф");
            Console.WriteLine("5. Показати історію статусів");

            int choice = ReadInt("Ваш вибір: ", 0, 5);

            isRunning = choice switch
            {
                1 => HandleAdd(parcels),
                2 => HandleShowAll(parcels, tariffName),
                3 => HandleAdvance(parcels),
                4 => HandleChooseTariff(parcels, ref tariffName),
                5 => HandleShowHistory(history),
                0 => false,
                _ => true // сюди потрапити неможливо: ReadInt уже обмежив ввід діапазоном 0-5
            };
        }

        Console.WriteLine($"Роботу завершено. Змін статусів за сеанс: {history.Count}.");
    }

    // === 4. Обробник події: іменований метод ===

    static void SendSms(object? sender, StatusChangedEventArgs<Parcel> e)
    {
        string status = e.NewStatus switch
        {
            ShipmentStatus.InTransit => "у дорозі",
            ShipmentStatus.Arrived => "прибула у відділення",
            ShipmentStatus.Received => "отримана",
            _ => "створена"
        };

        Console.WriteLine($"[SMS] SMS для {e.Item.Recipient}: посилка {e.Item.TrackingNumber} {status}");
    }

    // === 5. Методи для кожного пункту меню ===

    static bool HandleAdd(Tracker<Parcel> parcels)
    {
        string number = ReadNonEmpty("Номер: ");
        string recipient = ReadNonEmpty("Одержувач: ");
        decimal weight = ReadDecimal("Вага, кг: ", 0.01m);
        parcels.Add(new Parcel(number, recipient, weight));
        Console.WriteLine($"Посилку {number} додано.");
        return true;
    }

    static bool HandleShowAll(Tracker<Parcel> parcels, string tariffName)
    {
        if (parcels.Count == 0)
        {
            Console.WriteLine("Немає даних.");
            return true;
        }

        Console.WriteLine($"Посилки (тариф: {tariffName})");

        // Action<T>: лямбда замість окремого методу виведення
        parcels.ForEach(p => Console.WriteLine($"{p.TrackingNumber}: {p.Status}, {p.WeightKg} кг, {parcels.GetCost(p):0.##} грн, одержувач: {p.Recipient}"));
        return true;
    }

    static bool HandleAdvance(Tracker<Parcel> parcels)
    {
        string number = ReadNonEmpty("Номер посилки: ");

        // Func<T, bool>: лямбда захоплює локальну змінну number (замикання)
        List<Parcel> found = parcels.FindAll(p => p.TrackingNumber == number);

        if (found.Count == 0)
        {
            Console.WriteLine("Посилку не знайдено.");
        }
        else if (!parcels.AdvanceStatus(number)) // саме тут спричиняється подія StatusChanged
        {
            Console.WriteLine($"Посилка {number} вже отримана, статус не змінюється.");
        }

        return true;
    }

    static bool HandleChooseTariff(Tracker<Parcel> parcels, ref string tariffName)
    {
        Console.WriteLine("0 - стандартний, 1 - фіксований, 2 - експрес, 3 - акційний");

        int tariff = ReadInt("Тариф: ", 0, 3);

        // Func<T, decimal>: користувач обирає правило, клас Tracker<T> не змінюється
        Func<Parcel, decimal>? rule = tariff switch
        {
            1 => p => 70m,
            2 => p => 100 + p.WeightKg * 60,
            3 => p => p.WeightKg * 40 * 0.8m,
            _ => null // правило не задано: працює тариф за замовчуванням
        };

        tariffName = tariff switch
        {
            1 => "фіксований",
            2 => "експрес",
            3 => "акційний",
            _ => "стандартний"
        };

        parcels.SetTariff(rule);
        Console.WriteLine($"Обрано тариф: {tariffName}");
        return true;
    }

    static bool HandleShowHistory(List<string> history)
    {
        if (history.Count == 0)
        {
            Console.WriteLine("Історія порожня.");
            return true;
        }

        history.ForEach(h => Console.WriteLine($"- {h}"));
        return true;
    }

    // === 6. Допоміжні методи введення ===

    static string ReadNonEmpty(string prompt)
    {
        while (true)
        {
            Console.Write(prompt);
            string? input = Console.ReadLine();

            if (!string.IsNullOrWhiteSpace(input))
            {
                return input.Trim();
            }

            Console.WriteLine("Значення не може бути порожнім.");
        }
    }

    static int ReadInt(string prompt, int min = int.MinValue, int max = int.MaxValue)
    {
        while (true)
        {
            Console.Write(prompt);
            string? input = Console.ReadLine();

            if (int.TryParse(input, out int value) && value >= min && value <= max)
            {
                return value;
            }

            Console.WriteLine($"Некоректне значення. Введіть ціле число від {min} до {max}.");
        }
    }

    static decimal ReadDecimal(string prompt, decimal min = decimal.MinValue)
    {
        while (true)
        {
            Console.Write(prompt);
            string? input = Console.ReadLine()?.Replace(',', '.');

            if (decimal.TryParse(input, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out decimal value) && value >= min)
            {
                return value;
            }

            Console.WriteLine($"Некоректне значення. Введіть число не менше {min}.");
        }
    }
}
