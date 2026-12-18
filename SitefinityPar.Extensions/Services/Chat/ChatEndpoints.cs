using System;

namespace SitefinityPar.Extensions.Services.Chat
{
    internal sealed class ChatEndpoints
    {
        private ChatEndpoints(Uri knowledgeBoxDetails, Uri prediction)
        {
            this.KnowledgeBoxDetails = knowledgeBoxDetails;
            this.Prediction = prediction;
        }

        public Uri KnowledgeBoxDetails { get; }
        public Uri Prediction { get; }

        public static bool TryCreate(string baseUrl, string accountId, string knowledgeBoxId, out ChatEndpoints endpoints)
        {
            endpoints = null;
            Uri origin;
            if (string.IsNullOrWhiteSpace(knowledgeBoxId) ||
                !Guid.TryParse(accountId, out _) ||
                !Uri.TryCreate(baseUrl, UriKind.Absolute, out origin) ||
                origin.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(origin.UserInfo) ||
                origin.AbsolutePath != "/" || !string.IsNullOrEmpty(origin.Query) ||
                !string.IsNullOrEmpty(origin.Fragment))
            {
                return false;
            }

            var escapedKnowledgeBoxId = Uri.EscapeDataString(knowledgeBoxId);
            endpoints = new ChatEndpoints(
                new Uri(origin, "api/v1/account/" + Uri.EscapeDataString(accountId) + "/kb/" + escapedKnowledgeBoxId),
                new Uri(origin, "api/v1/kb/" + escapedKnowledgeBoxId + "/predict/chat"));
            return true;
        }
    }
}
