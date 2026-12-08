#nullable disable
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace CustomTestItAdapter
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public class TestItListenerAttribute : Attribute, ITestAction
    {
        private static readonly ConcurrentQueue<Action<TmsApiClient, string>> _queue = new();
        private static string _testRunId;
        private static Task _workerTask;
        private static readonly object _lock = new();
        private static readonly AsyncLocal<Stopwatch> _stopwatch = new();
        private static bool _isInitializationFailed = false;
        
        // Флаг, который говорит воркеру: "Новых задач не будет, заканчивай"
        private static bool _isFinishing = false;

        public void BeforeTest(ITest test)
        {
            if (test.IsSuite) return;
            _stopwatch.Value = Stopwatch.StartNew();

            if (_workerTask == null && !_isInitializationFailed)
            {
                lock (_lock)
                {
                    if (_workerTask == null && !_isInitializationFailed)
                    {
                        try
                        {
                            var config = TmsConfig.Load();
                            var client = new TmsApiClient(config);
                            
                            var runNumber = Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER");
                            var runName = !string.IsNullOrEmpty(runNumber) 
                                ? $"GitHub Actions Run #{runNumber}" 
                                : $"Local Run {DateTime.Now:yyyy-MM-dd HH:mm:ss}";

                            _testRunId = client.CreateTestRunAsync(runName).GetAwaiter().GetResult();
                            _workerTask = Task.Run(() => ProcessQueueAsync(client));
                        }
                        catch (Exception ex)
                        {
                            TestContext.Progress.WriteLine($"\n[CustomAdapter] ОШИБКА ИНИЦИАЛИЗАЦИИ TEST IT: {ex.Message}\n");
                            _isInitializationFailed = true; 
                        }
                    }
                }
            }
        }

        public void AfterTest(ITest test)
        {
            // ЕСЛИ ЭТО КОРНЕВАЯ СБОРКА (завершение всех тестов) - ЖДЕМ ОТПРАВКИ
            if (test.IsSuite)
            {
                if (test.Parent == null && !_isInitializationFailed) 
                {
                    TestContext.Progress.WriteLine("\n[CustomAdapter] Все тесты завершены. Ожидаем отправки результатов в Test IT...");
                    _isFinishing = true; // Говорим воркеру завершаться
                    
                    if (_workerTask != null)
                    {
                        // Ждем максимум 15 секунд, пока воркер отправит всё из очереди
                        _workerTask.Wait(TimeSpan.FromSeconds(15)); 
                    }
                    TestContext.Progress.WriteLine("[CustomAdapter] Отправка завершена.");
                }
                return;
            }

            if (_isInitializationFailed) return;

            _stopwatch.Value?.Stop();
            var duration = _stopwatch.Value?.ElapsedMilliseconds ?? 0;

            var nunitStatus = TestContext.CurrentContext.Result.Outcome.Status;
            int status = nunitStatus switch
            {
                TestStatus.Passed => 1,
                TestStatus.Failed => 2,
                TestStatus.Skipped => 3,
                _ => 1
            };

            var errorMessage = TestContext.CurrentContext.Result.Message ?? "";
            var stackTrace = TestContext.CurrentContext.Result.StackTrace ?? "";

            var traceId = Activity.Current?.TraceId.ToString();
            if (!string.IsNullOrEmpty(traceId))
            {
                errorMessage += $"\n\n[Trace ID: {traceId}]\nJaeger Link: http://jaeger.local/trace/{traceId}";
            }

            var extIdList = test.Properties["ExternalId"] as IList;
            var externalId = (extIdList != null && extIdList.Count > 0) 
                ? extIdList[0].ToString() 
                : test.FullName;

            var workItemIdsList = test.Properties["WorkItemIds"] as IList;
            var workItemIds = (workItemIdsList != null && workItemIdsList.Count > 0) 
                ? (string[])workItemIdsList[0] 
                : Array.Empty<string>();

            _queue.Enqueue((client, runId) =>
            {
                try
                {
                    client.SendTestResultAsync(runId, externalId, status, duration, errorMessage, stackTrace).GetAwaiter().GetResult();
                    if (workItemIds.Any())
                    {
                        client.LinkToWorkItemsAsync(externalId, workItemIds).GetAwaiter().GetResult();
                    }
                }
                catch (Exception ex)
                {
                    TestContext.Progress.WriteLine($"[CustomAdapter] ОШИБКА ОТПРАВКИ: {ex.Message}");
                }
            });
        }

        private static async Task ProcessQueueAsync(TmsApiClient client)
        {
            // Работаем, пока не дадут команду завершаться ИЛИ пока очередь не опустеет
            while (!_isFinishing || !_queue.IsEmpty)
            {
                if (_queue.TryDequeue(out var action))
                {
                    action(client, _testRunId); 
                }
                else
                {
                    await Task.Delay(100);
                }
            }
        }

        // Указываем NUnit, что мы хотим перехватывать не только тесты, но и завершение сборки
        public ActionTargets Targets => ActionTargets.Test | ActionTargets.Suite;
    }
}