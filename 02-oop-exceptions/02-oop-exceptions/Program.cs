using System.Globalization;

public enum DeveloperLevel
{
    Junior,
    Middle,
    Senior
}

public class Employee : IComparable<Employee>
{
    private double _baseSalary;

    public string FullName { get; }
    public double BaseSalary
    {
        get => _baseSalary;
        set
        {
            if (!double.IsFinite(value) || value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Базова зарплата має бути додатною.");
            _baseSalary = value;
        }
    }

    public Employee(string fullName, double baseSalary)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Ім'я не може бути порожнім.", nameof(fullName));
        FullName = fullName.Trim();
        BaseSalary = baseSalary;
    }

    public virtual double CalculateSalary() => BaseSalary;

    public int CompareTo(Employee? other) =>
        other is null ? 1 : CalculateSalary().CompareTo(other.CalculateSalary());
}

public sealed class Manager : Employee
{
    public const double BonusPerSubordinate = 1000;
    public int SubordinatesCount { get; }

    public Manager(string fullName, double baseSalary, int subordinatesCount)
        : base(fullName, baseSalary)
    {
        if (subordinatesCount < 0)
            throw new ArgumentOutOfRangeException(nameof(subordinatesCount), "Кількість підлеглих не може бути від'ємною.");
        SubordinatesCount = subordinatesCount;
    }

    public override double CalculateSalary() =>
        BaseSalary + SubordinatesCount * BonusPerSubordinate;
}

public sealed class Developer : Employee
{
    public DeveloperLevel Level { get; }

    public Developer(string fullName, double baseSalary, DeveloperLevel level)
        : base(fullName, baseSalary)
    {
        if (!Enum.IsDefined(level))
            throw new ArgumentOutOfRangeException(nameof(level), "Невідомий рівень розробника.");
        Level = level;
    }

    public override double CalculateSalary() => BaseSalary + Level switch
    {
        DeveloperLevel.Junior => 0,
        DeveloperLevel.Middle => 5000,
        DeveloperLevel.Senior => 10000,
        _ => throw new InvalidOperationException("Невідомий рівень розробника.")
    };
}

public class InsufficientFundsException : Exception
{
    public InsufficientFundsException(string message) : base(message) { }
}

public class BankAccount : IComparable<BankAccount>
{
    public string Owner { get; }
    public double Balance { get; protected set; }

    public BankAccount(string owner, double balance)
    {
        if (string.IsNullOrWhiteSpace(owner))
            throw new ArgumentException("Власник не може бути порожнім.", nameof(owner));
        if (!double.IsFinite(balance))
            throw new ArgumentOutOfRangeException(nameof(balance), "Баланс має бути скінченним числом.");
        Owner = owner.Trim();
        Balance = balance;
    }

    public void Deposit(double amount)
    {
        ValidateAmount(amount);
        Balance += amount;
    }

    public virtual void Withdraw(double amount)
    {
        ValidateAmount(amount);
        if (amount > Balance)
            throw new InsufficientFundsException("Недостатньо коштів на рахунку.");
        Balance -= amount;
    }

    public int CompareTo(BankAccount? other) =>
        other is null ? 1 : Balance.CompareTo(other.Balance);

    protected static void ValidateAmount(double amount)
    {
        if (!double.IsFinite(amount) || amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Сума має бути додатною.");
    }
}

public sealed class SavingsAccount : BankAccount
{
    public double MinimumBalance { get; }

    public SavingsAccount(string owner, double balance, double minimumBalance)
        : base(owner, balance)
    {
        if (!double.IsFinite(minimumBalance) || minimumBalance < 0)
            throw new ArgumentOutOfRangeException(nameof(minimumBalance), "Мінімальний залишок не може бути від'ємним.");
        if (balance < minimumBalance)
            throw new ArgumentException("Початковий баланс не може бути меншим за мінімальний залишок.", nameof(balance));
        MinimumBalance = minimumBalance;
    }

    public override void Withdraw(double amount)
    {
        ValidateAmount(amount);
        if (Balance - amount < MinimumBalance)
            throw new InsufficientFundsException("Після зняття буде порушено мінімальний залишок.");
        Balance -= amount;
    }
}

public sealed class CheckingAccount : BankAccount
{
    public double OverdraftLimit { get; }

    public CheckingAccount(string owner, double balance, double overdraftLimit)
        : base(owner, balance)
    {
        if (!double.IsFinite(overdraftLimit) || overdraftLimit < 0)
            throw new ArgumentOutOfRangeException(nameof(overdraftLimit), "Ліміт овердрафту не може бути від'ємним.");
        if (balance < 0)
            throw new ArgumentOutOfRangeException(nameof(balance), "Початковий баланс не може бути від'ємним.");
        OverdraftLimit = overdraftLimit;
    }

    public override void Withdraw(double amount)
    {
        ValidateAmount(amount);
        if (Balance - amount < -OverdraftLimit)
            throw new InsufficientFundsException("Перевищено ліміт овердрафту.");
        Balance -= amount;
    }
}

internal static class Program
{
    private static void Main()
    {
        while (true)
        {
            Console.WriteLine("\n=== Головне меню ===");
            Console.WriteLine("0. Вихід");
            Console.WriteLine("1. Співробітники");
            Console.WriteLine("2. Банківські рахунки");
            switch (ReadInt("Ваш вибір: ", 0, 2))
            {
                case 0: return;
                case 1: EmployeeMenu(); break;
                case 2: AccountMenu(); break;
            }
        }
    }

    private static void EmployeeMenu()
    {
        var employees = new List<Employee>();
        while (true)
        {
            Console.WriteLine("\n=== Співробітники ===");
            Console.WriteLine("0. Назад");
            Console.WriteLine("1. Додати співробітника");
            Console.WriteLine("2. Показати список із зарплатою");
            Console.WriteLine("3. Показати сумарний фонд");
            Console.WriteLine("4. Сортувати за зарплатою");
            int choice = ReadInt("Ваш вибір: ", 0, 4);
            if (choice == 0) return;
            try
            {
                if (choice == 1) AddEmployee(employees);
                else if (choice == 2) ShowEmployees(employees, employees);
                else if (choice == 3) Console.WriteLine($"Фонд: {employees.Sum(e => e.CalculateSalary()):F2}");
                else ShowEmployees(employees, employees.OrderByDescending(e => e).ToList());
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
            {
                Console.WriteLine($"Помилка: {ex.Message}");
            }
        }
    }

    private static void AddEmployee(List<Employee> employees)
    {
        Console.WriteLine("1. Менеджер   2. Розробник");
        int type = ReadInt("Посада: ", 1, 2);
        string name = ReadText("ПІБ: ");
        double salary = ReadPositiveDouble("Базова зарплата: ");
        if (type == 1)
            employees.Add(new Manager(name, salary, ReadInt("Кількість підлеглих: ", 0)));
        else
            employees.Add(new Developer(name, salary, (DeveloperLevel)ReadInt("Рівень (1-Junior, 2-Middle, 3-Senior): ", 1, 3) - 1));
        Console.WriteLine("Співробітника додано.");
    }

    private static void ShowEmployees(IEnumerable<Employee> source, IEnumerable<Employee> employees)
    {
        if (!employees.Any()) { Console.WriteLine("Немає даних."); return; }
        foreach (Employee employee in source)
            Console.WriteLine($"{employee.FullName} ({employee.GetType().Name}): {employee.CalculateSalary():F2}");
    }

    private static void AccountMenu()
    {
        var accounts = new List<BankAccount>();
        while (true)
        {
            Console.WriteLine("\n=== Банківські рахунки ===");
            Console.WriteLine("0. Назад");
            Console.WriteLine("1. Додати рахунок");
            Console.WriteLine("2. Поповнити рахунок");
            Console.WriteLine("3. Зняти кошти");
            Console.WriteLine("4. Показати рахунки за спаданням балансу");
            int choice = ReadInt("Ваш вибір: ", 0, 4);
            if (choice == 0) return;
            try
            {
                if (choice == 1) AddAccount(accounts);
                else if (choice == 2) ChangeBalance(accounts, false);
                else if (choice == 3) ChangeBalance(accounts, true);
                else ShowAccounts(accounts);
            }
            catch (InsufficientFundsException ex) { Console.WriteLine($"Помилка: {ex.Message}"); }
            catch (ArgumentException ex) { Console.WriteLine($"Помилка: {ex.Message}"); }
        }
    }

    private static void AddAccount(List<BankAccount> accounts)
    {
        Console.WriteLine("1. Ощадний   2. Поточний");
        int type = ReadInt("Тип: ", 1, 2);
        string owner = ReadText("Власник: ");
        double balance = ReadNonNegativeDouble("Початковий баланс: ");
        double parameter = ReadNonNegativeDouble(type == 1 ? "Мінімальний залишок: " : "Ліміт овердрафту: ");
        accounts.Add(type == 1
            ? new SavingsAccount(owner, balance, parameter)
            : new CheckingAccount(owner, balance, parameter));
        Console.WriteLine("Рахунок додано.");
    }

    private static void ChangeBalance(List<BankAccount> accounts, bool withdraw)
    {
        if (!TrySelectAccount(accounts, out BankAccount? account)) return;
        double amount = ReadPositiveDouble("Сума: ");
        if (withdraw) account!.Withdraw(amount); else account!.Deposit(amount);
        Console.WriteLine($"Новий баланс: {account.Balance:F2}");
    }

    private static bool TrySelectAccount(List<BankAccount> accounts, out BankAccount? account)
    {
        if (accounts.Count == 0) { Console.WriteLine("Немає рахунків."); account = null; return false; }
        ShowAccounts(accounts);
        int index = ReadInt("Номер рахунку: ", 1, accounts.Count) - 1;
        account = accounts[index];
        return true;
    }

    private static void ShowAccounts(IEnumerable<BankAccount> accounts)
    {
        var list = accounts.OrderByDescending(account => account).ToList();
        if (list.Count == 0) { Console.WriteLine("Немає рахунків."); return; }
        for (int i = 0; i < list.Count; i++)
            Console.WriteLine($"{i + 1}. {list[i].Owner} ({list[i].GetType().Name}): {list[i].Balance:F2}");
    }

    private static string ReadText(string prompt)
    {
        while (true)
        {
            Console.Write(prompt);
            string? value = Console.ReadLine();
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
            Console.WriteLine("Значення не може бути порожнім.");
        }
    }

    private static int ReadInt(string prompt, int min = int.MinValue, int max = int.MaxValue)
    {
        while (true)
        {
            Console.Write(prompt);
            if (int.TryParse(Console.ReadLine(), out int value) && value >= min && value <= max) return value;
            Console.WriteLine($"Введіть ціле число від {min} до {max}.");
        }
    }

    private static double ReadPositiveDouble(string prompt) => ReadDouble(prompt, false);
    private static double ReadNonNegativeDouble(string prompt) => ReadDouble(prompt, true);

    private static double ReadDouble(string prompt, bool allowZero)
    {
        while (true)
        {
            Console.Write(prompt);
            if (double.TryParse(Console.ReadLine(), NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
                && double.IsFinite(value) && (allowZero ? value >= 0 : value > 0))
                return value;
            Console.WriteLine(allowZero ? "Введіть невід'ємне число." : "Введіть додатне число.");
        }
    }
}
