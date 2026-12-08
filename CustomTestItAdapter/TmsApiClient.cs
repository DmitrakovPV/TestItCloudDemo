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
            _httpClient = new HttpClient { BaseAddress = new Uri(_config.Url), Timeout = TimeSpan.FromSeconds(10) };
            _httpClient.DefaultRequestHeaders.Add("Authorization", $"PrivateToken {_config.PrivateToken}");
        }

        public async Task<string> CreateTestRunAsync(string runName)
        {
            var payload = new { projectId = _config.ProjectId, name = runName, configurationId = _config.ConfigurationId };
            var response = await _httpClient.PostAsJsonAsync("api/v2/testRuns", payload);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<TestRunResponse>();
            return result.Id;
        }

        public async Task SendTestResultAsync(string testRunId, string externalId, int status, long duration, string errorMessage, string stackTrace)

        {
            var payload = new
            {
                autoTestExternalId = externalId,
                status = status,
                duration = duration,
                message = errorMessage,
                stackTrace = stackTrace
            };
            var response = await _httpClient.PostAsJsonAsync($"api/v2/testRuns/{testRunId}/testResults", payload);
            response.EnsureSuccessStatusCode();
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

        // ДОБАВЬТЕ ЭТОТ МЕТОД В КЛАСС TmsApiClient:
        public async Task CloseTestRunAsync(string testRunId)
        {
            var payload = new { };
            var response = await _httpClient.PostAsJsonAsync($"api/v2/testRuns/{testRunId}/close", payload);
            // Если не получилось закрыть - просто игнорируем, чтобы не ломать тесты
        }

        private class TestRunResponse { public string Id { get; set; } }
        private class AutoTestResponse { public string Id { get; set; } }
    }
}