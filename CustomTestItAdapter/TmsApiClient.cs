#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace CustomTestItAdapter
{
    public class TmsConfig
    {
        public string Url { get; set; }
        public string PrivateToken { get; set; }
        public string ProjectId { get; set; }
        public string ConfigurationId { get; set; }

        public static TmsConfig Load()
        {
            var config = new TmsConfig();
            var configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Tms.config.json");
            
            if (File.Exists(configPath))
            {
                var json = File.ReadAllText(configPath);
                config = JsonSerializer.Deserialize<TmsConfig>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }

            // Переопределение из переменных окружения (для CI/CD)
            config.Url = Environment.GetEnvironmentVariable("TMS_URL") ?? config.Url;
            config.PrivateToken = Environment.GetEnvironmentVariable("TMS_PRIVATE_TOKEN") ?? config.PrivateToken;
            config.ProjectId = Environment.GetEnvironmentVariable("TMS_PROJECT_ID") ?? config.ProjectId;
            config.ConfigurationId = Environment.GetEnvironmentVariable("TMS_CONFIGURATION_ID") ?? config.ConfigurationId;

            return config;
        }
    }

    public class TmsApiClient
    {
        private readonly HttpClient _httpClient;
        private readonly TmsConfig _config;

        public TmsApiClient(TmsConfig config)
        {
            _config = config;
            _httpClient = new HttpClient 
            { 
                BaseAddress = new Uri(_config.Url),
                Timeout = TimeSpan.FromSeconds(15) 
            };
            _httpClient.DefaultRequestHeaders.Add("Authorization", $"PrivateToken {_config.PrivateToken}");
        }

        public async Task<string> CreateTestRunAsync(string runName)
        {
            var payload = new 
            { 
                projectId = _config.ProjectId, 
                name = runName, 
                configurationId = _config.ConfigurationId 
            };
            
            var response = await _httpClient.PostAsJsonAsync("api/v2/testRuns", payload);
            if (!response.IsSuccessStatusCode) 
            {
                var err = await response.Content.ReadAsStringAsync();
                throw new Exception($"Ошибка создания TestRun: {response.StatusCode} - {err}");
            }
            
            var result = await response.Content.ReadFromJsonAsync<TestRunResponse>();
            return result.Id;
        }

        public async Task SendTestResultAsync(string testRunId, string externalId, string outcome, long duration, string errorMessage, string stackTrace)
        {
            // API ожидает массив и строковое поле "outcome"
            var payload = new[] 
            {
                new
                {
                    autoTestExternalId = externalId, 
                    configurationId = _config.ConfigurationId,
                    outcome = outcome, 
                    duration = duration,
                    message = errorMessage,
                    stackTrace = stackTrace
                }
            };
            
            var response = await _httpClient.PostAsJsonAsync($"api/v2/testRuns/{testRunId}/testResults", payload);
            if (!response.IsSuccessStatusCode) 
            {
                var err = await response.Content.ReadAsStringAsync();
                throw new Exception($"Ошибка отправки результата: {response.StatusCode} - {err}");
            }
        }

        public async Task LinkToWorkItemsAsync(string externalId, IEnumerable<string> workItemIds)
        {
            // Ищем внутренний UUID автотеста по его externalId
            var autoTestsResponse = await _httpClient.GetAsync($"api/v2/autoTests?projectId={_config.ProjectId}&externalId={externalId}");
            if (!autoTestsResponse.IsSuccessStatusCode) return;

            var autoTests = await autoTestsResponse.Content.ReadFromJsonAsync<List<AutoTestResponse>>();
            if (autoTests == null || autoTests.Count == 0) return;

            var autoTestId = autoTests[0].Id;

            // Привязываем к каждому ID ручного тест-кейса
            foreach (var workItemId in workItemIds)
            {
                var payload = new { id = workItemId };
                var resp = await _httpClient.PostAsJsonAsync($"api/v2/autoTests/{autoTestId}/workItems", payload);
                if (!resp.IsSuccessStatusCode)
                {
                    var err = await resp.Content.ReadAsStringAsync();
                    Console.Error.WriteLine($"[CustomAdapter] Ошибка привязки к WorkItem {workItemId}: {err}");
                }
            }
        }

        private class TestRunResponse { public string Id { get; set; } }
        private class AutoTestResponse { public string Id { get; set; } }
    }
}