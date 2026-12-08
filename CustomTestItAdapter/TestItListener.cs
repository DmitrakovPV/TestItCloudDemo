#nullable disable
using System;
using System.Collections;
using System.Diagnostics;
using System.Threading.Tasks;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace CustomTestItAdapter
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public class TestItListenerAttribute : Attribute, ITestAction
    {
        private static string _testRunId;
        private static bool _isInitializationFailed = false;
        private static readonly object _lock = new();
        private static readonly AsyncLocal<Stopwatch> _stopwatch = new();

        public void BeforeTest(ITest test)
        {
            if (test.IsSuite) return;
            _stopwatch.Value = Stopwatch.StartNew();

            if (_testRunId == null && !_isInitializationFailed)
            {
                lock (_lock)
                {
                    if (_testRunId == null && !_isInitializationFailed)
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
                            Console.Error.WriteLine($"[CustomAdapter] Успешно создан TestRun: {_testRunId}");
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"\n[CustomAdapter] ОШИБКА ИНИЦИАЛИЗАЦИИ: {ex.Message}\n");
                            _isInitializationFailed = true; 
                        }
                    }
                }
            }
        }

        public void AfterTest(ITest test)
        {
            if (test.IsSuite || _isInitializationFailed || _testRunId == null) return;

            _stopwatch.Value?.Stop();
            var duration = _stopwatch.Value?.ElapsedMilliseconds ?? 0;

            var nunitStatus = TestContext.CurrentContext.Result.Outcome.Status;
            // Переводим статус NUnit в строку, которую ожидает API (outcome)
            string outcome = nunitStatus switch
            {
                TestStatus.Passed => "Passed",
                TestStatus.Failed => "Failed",
                TestStatus.Skipped => "Skipped",
                _ => "Passed" // Inconclusive, Warning и т.д. считаем как Passed для API
            };

            var errorMessage = TestContext.CurrentContext.Result.Message ?? "";
            var stackTrace = TestContext.CurrentContext.Result.StackTrace ?? "";

            var traceId = Activity.Current?.TraceId.ToString();
            if (!string.IsNullOrEmpty(traceId))
            {
                errorMessage += $"\n\n[Trace ID: {traceId}]\nJaeger Link: http://jaeger.local/trace/{traceId}";
            }

            // Правильное извлечение свойств через IList (так как PropertyBag возвращает IList)
            var extIdList = test.Properties["ExternalId"] as IList;
            var externalId = (extIdList != null && extIdList.Count > 0) 
                ? extIdList[0].ToString() 
                : test.FullName;

            var workItemIdsList = test.Properties["WorkItemIds"] as IList;
            var workItemIds = (workItemIdsList != null && workItemIdsList.Count > 0) 
                ? (string[])workItemIdsList[0] 
                : Array.Empty<string>();

            // СИНХРОННАЯ ОТПРАВКА (чтобы VSTest не убил процесс раньше времени)
            try
            {
                var config = TmsConfig.Load();
                var client = new TmsApiClient(config);
                
                Console.Error.WriteLine($"[CustomAdapter] Отправка результата для {externalId} (outcome: {outcome})...");
                
                client.SendTestResultAsync(_testRunId, externalId, outcome, duration, errorMessage, stackTrace).GetAwaiter().GetResult();
                
                if (workItemIds.Length > 0)
                {
                    client.LinkToWorkItemsAsync(externalId, workItemIds).GetAwaiter().GetResult();
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"\n[CustomAdapter] ОШИБКА ОТПРАВКИ РЕЗУЛЬТАТА: {ex.Message}\n");
            }
        }

        public ActionTargets Targets => ActionTargets.Test;
    }
}