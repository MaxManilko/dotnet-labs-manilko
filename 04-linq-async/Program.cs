using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

record LogEntry(string Server, DateTime Time, string Level, string Endpoint, int ResponseMs);

record ServerInfo(string Name, string Region, int SlaMs);

class Program
{
    // === 1. Стан програми: завантажені дані ===
    static List<LogEntry> _logs = new();

    // Налаштування JSON: відступи та читабельна кирилиця
    static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    // Друга колекція для Join: заповнена в коді, не завантажується
    static readonly List<ServerInfo> _servers = new()
    {
        new("web-01", "Київ", 300),
        new("web-02", "Вінниця", 400),
        new("web-03", "Львів", 250),
        new("web-04", "Одеса", 500), // резервний сервер
    };

    static async Task Main()
    {
        bool isRunning = true;

        while (isRunning)
        {
            Console.WriteLine("\n=== Меню ===");
            Console.WriteLine("0. Вихід");
            Console.WriteLine("1. Завантажити журнали (одночасно)");
            Console.WriteLine("2. Завантажити журнали (послідовно)");
            Console.WriteLine("3. Статистика по серверах");
            Console.WriteLine("4. Порушення SLA");
            Console.WriteLine("5. Помилки за ендпоінтом");
            Console.WriteLine("6. Перевірка сервера");
            Console.WriteLine("7. Зберегти статистику у файл");

            int choice = ReadInt("Ваш вибір: ", 0, 7);

            isRunning = choice switch
            {
                1 => await HandleLoadAsync(parallel: true),
                2 => await HandleLoadAsync(parallel: false),
                3 => HandleServerStats(),
                4 => HandleSlaViolations(),
                5 => HandleErrorsByEndpoint(),
                6 => HandleCheckServer(),
                7 => await HandleSaveReportAsync(),
                0 => false,
                _ => true // сюди потрапити неможливо: ReadInt уже обмежив ввід діапазоном 0-7
            };
        }
    }

    // === 2. Асинхронне «джерело даних» (імітація звернення до сервера) ===

    static async Task<List<LogEntry>> LoadLogsAsync(string server, int delayMs)
    {
        await Task.Delay(delayMs);

        DateTime now = DateTime.Now;

        return server switch
        {
            "web-01" => new List<LogEntry>
            {
                new("web-01", now.AddMinutes(-58), "INFO", "/api/products", 120),
                new("web-01", now.AddMinutes(-51), "INFO", "/api/orders", 210),
                new("web-01", now.AddMinutes(-44), "WARN", "/api/orders", 340),
                new("web-01", now.AddMinutes(-37), "ERROR", "/api/login", 520),
                new("web-01", now.AddMinutes(-30), "INFO", "/api/login", 95),
                new("web-01", now.AddMinutes(-22), "INFO", "/api/products", 150),
                new("web-01", now.AddMinutes(-15), "ERROR", "/api/orders", 610),
                new("web-01", now.AddMinutes(-6), "INFO", "/api/products", 180),
            },
            "web-02" => new List<LogEntry>
            {
                new("web-02", now.AddMinutes(-55), "INFO", "/api/orders", 260),
                new("web-02", now.AddMinutes(-48), "INFO", "/api/products", 190),
                new("web-02", now.AddMinutes(-40), "WARN", "/api/products", 380),
                new("web-02", now.AddMinutes(-33), "INFO", "/api/login", 140),
                new("web-02", now.AddMinutes(-25), "ERROR", "/api/orders", 720),
                new("web-02", now.AddMinutes(-18), "INFO", "/api/orders", 300),
                new("web-02", now.AddMinutes(-9), "INFO", "/api/login", 110),
            },
            "web-03" => new List<LogEntry>
            {
                new("web-03", now.AddMinutes(-57), "INFO", "/api/login", 80),
                new("web-03", now.AddMinutes(-50), "INFO", "/api/products", 130),
                new("web-03", now.AddMinutes(-43), "INFO", "/api/orders", 200),
                new("web-03", now.AddMinutes(-35), "WARN", "/api/login", 270),
                new("web-03", now.AddMinutes(-28), "INFO", "/api/products", 160),
                new("web-03", now.AddMinutes(-20), "ERROR", "/api/login", 450),
                new("web-03", now.AddMinutes(-12), "INFO", "/api/orders", 220),
                new("web-03", now.AddMinutes(-7), "INFO", "/api/products", 140),
                new("web-03", now.AddMinutes(-3), "WARN", "/api/orders", 290),
            },
            _ => new List<LogEntry>() // web-04: резервний, запитів за період не було
        };
    }

    // === 3. Методи для кожного пункту меню ===

    static async Task<bool> HandleLoadAsync(bool parallel)
    {
        Console.WriteLine("Завантаження...");
        var sw = Stopwatch.StartNew();
        List<LogEntry>[] parts;

        // Затримка відповіді кожного сервера, мс
        var delays = new Dictionary<string, int>
        {
            ["web-01"] = 2000,
            ["web-02"] = 1500,
            ["web-03"] = 1200,
            ["web-04"] = 1000,
        };

        if (parallel)
        {
            // Усі запити запускаються одразу, чекаємо на найдовший
            var tasks = new List<Task<List<LogEntry>>>();

            foreach (ServerInfo server in _servers)
            {
                tasks.Add(LoadLogsAsync(server.Name, delays[server.Name]));
            }

            parts = await Task.WhenAll(tasks);
        }
        else
        {
            // Кожен наступний запит стартує лише після завершення попереднього
            var list = new List<List<LogEntry>>();

            foreach (ServerInfo server in _servers)
            {
                list.Add(await LoadLogsAsync(server.Name, delays[server.Name]));
            }

            parts = list.ToArray();
        }

        sw.Stop();

        _logs = parts.SelectMany(p => p).ToList();

        Console.WriteLine($"Усього записів: {_logs.Count}, час: {sw.ElapsedMilliseconds} мс.");
        return true;
    }

    static bool HandleServerStats()
    {
        if (!HasData())
        {
            return true;
        }

        foreach (var s in BuildServerStats())
        {
            if (s.Total == 0)
            {
                Console.WriteLine($"{s.Server} ({s.Region}): немає запитів");
                continue;
            }

            Console.WriteLine($"{s.Server} ({s.Region}): INFO {s.Info}, WARN {s.Warn}, ERROR {s.Error}; " +
                              $"середній час {s.AvgMs:0} мс, максимальний {s.MaxMs} мс");
        }

        return true;
    }

    static bool HandleSlaViolations()
    {
        if (!HasData())
        {
            return true;
        }

        // Query-синтаксис з join: SLA сервера береться з другої колекції
        var found =
            (from l in _logs
             join s in _servers on l.Server equals s.Name
             where l.ResponseMs > s.SlaMs
             orderby l.Server, l.ResponseMs descending
             select new { l.Server, l.Endpoint, l.Level, l.ResponseMs, s.SlaMs, l.Time })
            .ToList();

        if (!found.Any())
        {
            Console.WriteLine("Порушень SLA не знайдено.");
            return true;
        }

        foreach (var f in found)
        {
            Console.WriteLine($"{f.Server}: {f.Endpoint} [{f.Level}] {f.ResponseMs} мс (SLA {f.SlaMs} мс), {f.Time:HH:mm}");
        }

        return true;
    }

    static bool HandleErrorsByEndpoint()
    {
        if (!HasData())
        {
            return true;
        }

        string endpoint = ReadNonEmpty("Ендпоінт: ");

        var errors = _logs
            .Where(l => l.Level == "ERROR" && l.Endpoint.Equals(endpoint, StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => l.Time)
            .Select(l => new { l.Time, l.Server, l.ResponseMs })
            .ToList();

        if (!errors.Any())
        {
            Console.WriteLine("Помилок не знайдено.");
            return true;
        }

        foreach (var e in errors)
        {
            Console.WriteLine($"{e.Time:HH:mm:ss}, {e.Server}, {e.ResponseMs} мс");
        }

        return true;
    }

    static bool HandleCheckServer()
    {
        if (!HasData())
        {
            return true;
        }

        string name = ReadNonEmpty("Сервер: ");
        ServerInfo? server = _servers.FirstOrDefault(s => s.Name == name);

        if (server is null)
        {
            Console.WriteLine("Сервер не знайдено.");
            return true;
        }

        var serverLogs = _logs.Where(l => l.Server == server.Name).ToList();

        // Граничний випадок: All на порожній послідовності повертає true
        if (!serverLogs.Any())
        {
            Console.WriteLine($"{server.Name}: немає даних для перевірки.");
            return true;
        }

        bool allOk = serverLogs.All(l => l.ResponseMs <= server.SlaMs);

        Console.WriteLine(allOk
            ? $"{server.Name}: усі запити вклалися в SLA ({server.SlaMs} мс)."
            : $"{server.Name}: є запити, що перевищили SLA ({server.SlaMs} мс).");

        return true;
    }

    static async Task<bool> HandleSaveReportAsync()
    {
        if (!HasData())
        {
            return true;
        }

        var report = BuildServerStats();

        string json = JsonSerializer.Serialize(report, _jsonOptions);

        try
        {
            await File.WriteAllTextAsync("report.json", json);
            Console.WriteLine("Звіт збережено у файл report.json");
        }
        catch (IOException ex)
        {
            Console.WriteLine($"Не вдалося зберегти звіт: {ex.Message}");
        }

        return true;
    }

    // === 4. Допоміжні методи ===

    // Статистика будується від довідника серверів, щоб сервер без запитів теж потрапив у результат
    static List<ServerStats> BuildServerStats()
    {
        // GroupBy з агрегатними функціями: групи є лише для серверів, які мають записи
        var byServer = _logs
            .GroupBy(l => l.Server)
            .Select(g => new
            {
                Server = g.Key,
                Total = g.Count(),
                Info = g.Count(l => l.Level == "INFO"),
                Warn = g.Count(l => l.Level == "WARN"),
                Error = g.Count(l => l.Level == "ERROR"),
                AvgMs = g.Average(l => l.ResponseMs),
                MaxMs = g.Max(l => l.ResponseMs)
            })
            .ToList();

        // GroupJoin з довідником: сервер без запитів отримує порожню групу, а не зникає
        return _servers
            .GroupJoin(
                byServer,
                s => s.Name,
                g => g.Server,
                (s, group) => group.Any()
                    ? new ServerStats(s.Name, s.Region, group.First().Total, group.First().Info,
                        group.First().Warn, group.First().Error, group.First().AvgMs, group.First().MaxMs)
                    : new ServerStats(s.Name, s.Region, 0, 0, 0, 0, 0, 0))
            .ToList();
    }

    static bool HasData()
    {
        if (_logs.Count > 0)
        {
            return true;
        }

        Console.WriteLine("Немає даних. Спочатку завантажте їх (пункт 1 або 2).");
        return false;
    }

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
}

record ServerStats(string Server, string Region, int Total, int Info, int Warn, int Error, double AvgMs, int MaxMs);
