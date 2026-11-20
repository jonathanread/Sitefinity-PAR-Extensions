using SitefinityWebApp.Services.Chat.Clients;
using SitefinityWebApp.Services.Chat.Models;
using SitefinityWebApp.Services.Chat.Serialization;
using System;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Telerik.Microsoft.Practices.EnterpriseLibrary.Caching;
using Telerik.Microsoft.Practices.EnterpriseLibrary.Caching.Expirations;
using Telerik.Sitefinity.Services;

namespace SitefinityWebApp.Services.Chat
{
    internal sealed class SearchConfigurationService
    {
        private readonly AgenticRagHttpClient client;

        public SearchConfigurationService(AgenticRagHttpClient client)
        {
            this.client = client;
        }

        public async Task<SearchConfiguration> GetAsync(Uri endpoint, string token,
            string requestedConfigurationName, CancellationToken cancellationToken)
        {
            var cacheManager = SystemManager.GetCacheManager(CacheManagerInstance.Global);
            var cacheItemKey = GetCacheKey(endpoint, requestedConfigurationName);
            var cachedResponse = cacheManager.GetData(cacheItemKey) as string;
            if (cachedResponse != null)
            {
                return SearchConfigurationParser.Parse(cachedResponse, requestedConfigurationName);
            }

            using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint))
            {
                var body = await this.client.SendAsync(request, token, "application/json",
                    4 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
                var configuration = SearchConfigurationParser.Parse(body, requestedConfigurationName);
                cacheManager.Add(cacheItemKey, body, CacheItemPriority.Normal, null,
                    new AbsoluteTime(TimeSpan.FromMinutes(5)));
                return configuration;
            }
        }

        private static string GetCacheKey(Uri endpoint, string requestedConfigurationName)
        {
            var keySource = endpoint.AbsoluteUri + "\n" + requestedConfigurationName;
            using (var sha256 = SHA256.Create())
            {
                return "CustomChat.SearchConfiguration." +
                    BitConverter.ToString(sha256.ComputeHash(Encoding.UTF8.GetBytes(keySource))).Replace("-", string.Empty);
            }
        }
    }
}
