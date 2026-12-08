#nullable disable
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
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
                            // Если упало - пишем в консоль, но НЕ ломаем тесты!
                            Console.WriteLine($"\n[CustomAdapter] ОШИБКА ИНИЦИАЛИЗАЦИИ TEST IT: {ex.Message}");
                            Console.WriteLine("[CustomAdapter] Результаты не будут отправлены в TMS.\n");
                            _isInitializationFailed = true; 
                        }
                    }
                }
            }
        }

        public void AfterTest(ITest test)
        {
            if (test.IsSuite || _isInitializationFailed) return;

            _stopwatch.Value?.Stop();
            var duration = _stopwatch.Value?.ElapsedMilliseconds ?? 0;

            var nunitStatus = TestContext.CurrentContext.Result.Outcome.Status;
            int status;
            switch (nunitStatus)
            {
                case NUnit.Framework.Interfaces.TestStatus.Passed:
                    status = 1;
                    break;
                case NUnit.Framework.Interfaces.TestStatus.Failed:
                    status = 2;
                    break;
                case NUnit.Framework.Interfaces.TestStatus.Skipped:
                    status = 3;
                    break;
                default:
                    status = 1; // По умолчанию Passed
                    break;
            }
            var errorMessage = TestContext.CurrentContext.Result.Message ?? "";
            var stackTrace = TestContext.CurrentContext.Result.StackTrace ?? "";

            var traceId = Activity.Current?.TraceId.ToString();
            if (!string.IsNullOrEmpty(traceId))
            {
                errorMessage += $"\n\n[Trace ID: {traceId}]\nJaeger Link: http://jaeger.local/trace/{traceId}";
            }

            // СТАЛО:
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
                    Console.WriteLine($"[CustomAdapter] Ошибка отправки: {ex.Message}");
                }
            });
        }

        private static async Task ProcessQueueAsync(TmsApiClient client)
        {
            while (true)
            {
                if (_queue.TryDequeue(out var action))
                {
                    try 
                    { 
                        action(client, _testRunId); 
                    } 
                    catch (Exception ex) 
                    { 
                        // ВОТ ЗДЕСЬ МЫ УВИДИМ ОШИБКУ В ЛОГАХ GITHUB ACTIONS
                        Console.WriteLine($"\n[CustomAdapter] ОШИБКА ОТПРАВКИ: {ex.Message}");
                    }
                }
                else
                {
                    await Task.Delay(500);
                }
            }
        }

        static TestItListenerAttribute()
        {
            // Когда процесс dotnet test завершается, закрываем прогон
            AppDomain.CurrentDomain.ProcessExit += (sender, e) =>
            {
                if (!string.IsNullOrEmpty(_testRunId))
                {
                    try
                    {
                        var config = TmsConfig.Load();
                        var client = new TmsApiClient(config);
                        // Даем воркеру 2 секунды, чтобы он отправил всё из очереди
                        Task.Delay(2000).Wait();
                        client.CloseTestRunAsync(_testRunId).GetAwaiter().GetResult();
                    }
                    catch { }
                }
            };
        }

        public ActionTargets Targets => ActionTargets.Test;
    }
}