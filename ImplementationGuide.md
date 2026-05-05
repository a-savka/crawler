# Руководство по реализации — Распределённый веб-краулер

## Основные компоненты

### MasterCoordinator
Главный оркестратор. Инициализирует все подсистемы и управляет жизненным циклом обхода по ссылкам.

```csharp
var coordinator = new MasterCoordinator(config, perfMonitor, cancellationToken);
await coordinator.StartAsync();
coordinator.PrintResults();
```

Обязанности:
- Создание `VisitedUrlsTracker`, `ResultCollector`, `UrlScheduler`, `HeartbeatMonitor`
- Запуск `WorkerPool` с N рабочими процессами через `Task.Run`
- Мониторинг завершения (очередь пуста + нет активной обработки)
- Корректное завершение и агрегация результатов

### CrawlerWorker
Рабочий модуль. Извлекает задачи из очереди и обрабатывает их через конвейер.

```csharp
var worker = new CrawlerWorker(
    workerId, scheduler, visitedTracker, resultCollector,
    config, cancellationToken, activeTasks, heartbeatMonitor,
    onTaskProcessingStarted, onTaskProcessingCompleted
);
await worker.RunAsync();
```

Основной цикл:
1. `scheduler.TryDequeue(out task)` — получение следующего URL
2. `visitedTracker.TryMarkVisited(task.Url)` — предотвращение дубликатов
3. `ProcessTaskAsync(task)` — создание конвейера, загрузка, парсинг, поиск
4. Коллбэки вывода: добавление результатов, постановка новых ссылок в очередь
5. Повтор до опустошения очереди или отмены

### ProcessingPipeline (TPL Dataflow)
4-блочный конвейер на каждого рабочего:

```csharp
var pipeline = new ProcessingPipeline(
    httpClient, htmlParser, searchText, delayMs, cancellationToken,
    onLinksFound: (url, links) => { /* постановка новых ссылок в очередь */ },
    onResult: (result) => { /* сохранение результата */ }
);

await pipeline.PostAsync(url);
await pipeline.WaitCompletionAsync();
```

Блоки:
- **DownloadBlock**: `HttpClient.GetAsync` с задержкой между запросами
- **ParseBlock**: `HtmlParser.ExtractLinks` + `ExtractText`
- **SearchBlock**: `Contains(searchText, OrdinalIgnoreCase)`
- **OutputBlock**: Вызов коллбэков для результатов и новых ссылок

### UrlScheduler
Очередь производитель-потребитель на основе `BlockingCollection<UrlTask>`:

```csharp
var scheduler = new UrlScheduler();
scheduler.Enqueue(new UrlTask("https://example.com", 2));
bool gotTask = scheduler.TryDequeue(out var task, timeoutMs: 100);
scheduler.CompleteAdding(); // сигнал об отсутствии новых задач
```

### HeartbeatMonitor
Фоновый монитор активности рабочих процессов:

```csharp
var monitor = new HeartbeatMonitor(cancellationToken, timeout: TimeSpan.FromSeconds(30));
monitor.RegisterWorker(workerId);
monitor.Start(); // запуск фоновой проверки
// ...
monitor.RecordActivity(workerId); // вызов при обработке задачи рабочим
```

## Структура проекта

```
Lab13/
├── Program.cs                    # Точка входа, разбор CLI, обработчик Ctrl+C
├── Models/
│   ├── UrlTask.cs                # Задача: URL + глубина
│   ├── PageData.cs               # Загруженные данные страницы
│   ├── ParsedPage.cs             # Спарсенная страница: ссылки + текст
│   └── SearchResult.cs           # Результат поиска со статистикой
├── Interfaces/
│   ├── ILoadBalancingStrategy.cs # Интерфейс балансировки нагрузки
│   └── IHtmlParser.cs            # Интерфейс HTML-парсера
├── Core/
│   ├── Configuration.cs          # CLI-конфигурация
│   ├── MasterCoordinator.cs      # Главный оркестратор
│   ├── SequentialCoordinator.cs  # Последовательная реализация (базовая)
│   ├── CrawlerWorker.cs          # Логика рабочей задачи
│   ├── UrlScheduler.cs           # Очередь задач на BlockingCollection
│   ├── VisitedUrlsTracker.cs     # Дедупликация на ConcurrentDictionary
│   ├── ResultCollector.cs        # ConcurrentBag результатов + статистика
│   ├── WorkerPool.cs             # Управление пулом задач
│   ├── HeartbeatMonitor.cs       # Мониторинг активности рабочих
│   ├── HtmlParser.cs             # HTML-парсинг на основе регулярных выражений
│   ├── RoundRobinStrategy.cs     # Балансировка нагрузки Round Robin
│   └── LeastLoadedStrategy.cs    # Балансировка нагрузки наименее загруженный
├── Pipeline/
│   └── ProcessingPipeline.cs     # 4-блочный конвейер TPL Dataflow
└── Infrastructure/
    ├── Logger.cs                 # Потокобезопасный консольный логгер
    └── PerformanceMonitor.cs     # Бенчмаркинг на основе Stopwatch
```

## Параметры конфигурации

| Флаг | Тип | По умолчанию | Описание |
|---|---|---|---|
| `--url` | string | (обязательно) | Начальный URL для обхода |
| `--search` | string | (обязательно) | Текст для поиска по страницам |
| `--depth` | int | 3 | Максимальная глубина перехода по ссылкам |
| `--delay` | int | 200 | Задержка между запросами (миллисекунды) |
| `--workers` | int | 4 | Количество параллельных рабочих задач |
| `--strategy` | string | roundrobin | Балансировка нагрузки: `roundrobin` или `leastloaded` |
| `--benchmark` | flag | off | Запуск сравнения последовательного и параллельного режимов |
| `--help` | flag | — | Показать справочное сообщение |

## Запуск приложения

### Базовый обход
```bash
dotnet run -- --url https://example.com --search "Example"
```

### Глубокий обход с несколькими рабочими
```bash
dotnet run -- --url https://example.com --search "Example" --depth 2 --workers 4 --delay 100
```

### Режим бенчмарка
```bash
dotnet run -- --url https://example.com --search "Example" --benchmark
```

### Отмена во время выполнения
Нажмите `Ctrl+C` для корректного завершения с частичными результатами.

## Примечания к развёртыванию

### Локальный запуск
Приложение автономно — внешние сервисы не требуются. Только среда выполнения .NET 8.

### Ресурсы
- **Память**: Каждая страница обрабатывается и отбрасывается; полное кэширование отсутствует. Потребление памяти масштабируется с размером очереди и количеством результатов.
- **Сеть**: `--delay` контролирует частоту запросов для избежания перегрузки целевых серверов. По умолчанию 200мс = ~5 запр/с на воркер.
- **ЦП**: `--workers` контролирует параллелизм задавая число воркеров.

### Настройка производительности
- Увеличить `--workers` для сайтов с быстрыми ответами

- Уменьшить `--delay`, если целевой сервер это позволяет

- Уменьшить `--depth` для более быстрого выполнения с меньшим покрытием

  
