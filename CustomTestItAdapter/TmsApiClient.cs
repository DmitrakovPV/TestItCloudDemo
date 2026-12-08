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

            // Переопределение из переменных окружения (для GitHub Actions)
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
                Timeout = TimeSpan.FromSeconds(15) // Таймаут, чтобы не висло вечно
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

        public async Task SendTestResultAsync(string testRunId, string externalId, int status, long duration, string errorMessage, string stackTrace)
        {
            // 1. Ищем автотест по его внешнему ID
            var autoTestsResponse = await _httpClient.GetAsync($"api/v2/autoTests?projectId={_config.ProjectId}&externalId={externalId}");
            string autoTestId = null;
            
            if (autoTestsResponse.IsSuccessStatusCode)
            {
                var autoTests = await autoTestsResponse.Content.ReadFromJsonAsync<List<AutoTestResponse>>();
                if (autoTests != null && autoTests.Count > 0)
                {
                    autoTestId = autoTests[0].Id;
                }
            }

            // 2. Если автотеста нет, создаем его, чтобы API не выдало ошибку 400
            if (string.IsNullOrEmpty(autoTestId))
            {
                var createPayload = new { projectId = _config.ProjectId, externalId = externalId, name = externalId };
                var createResp = await _httpClient.PostAsJsonAsync("api/v2/autoTests", createPayload);
                
                if (createResp.IsSuccessStatusCode)
                {
                    var created = await createResp.Content.ReadFromJsonAsync<AutoTestResponse>();
                    autoTestId = created.Id;
                }
                else
                {
                    var err = await createResp.Content.ReadAsStringAsync();
                    throw new Exception($"Ошибка создания автотеста {externalId}: {createResp.StatusCode} - {err}");
                }
            }

            // 3. Отправляем результат
            var payload = new
            {
                configurationId = _config.ConfigurationId,
                autoTestId = autoTestId,
                status = status, 
                duration = duration,
                message = errorMessage,
                stackTrace = stackTrace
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
            var autoTestsResponse = await _httpClient.GetAsync($"api/v2/autoTests?projectId={_config.ProjectId}&externalId={externalId}");
            if (!autoTestsResponse.IsSuccessStatusCode) return;

            var autoTests = await autoTestsResponse.Content.ReadFromJsonAsync<List<AutoTestResponse>>();
            if (autoTests == null || autoTests.Count == 0) return;

            var autoTestId = autoTests[0].Id;

            foreach (var workItemId in workItemIds)
            {
                var payload = new { id = workItemId };
                await _httpClient.PostAsJsonAsync($"api/v2/autoTests/{autoTestId}/workItems", payload);
            }
        }

        private class TestRunResponse { public string Id { get; set; } }
        private class AutoTestResponse { public string Id { get; set; } }
    }
}