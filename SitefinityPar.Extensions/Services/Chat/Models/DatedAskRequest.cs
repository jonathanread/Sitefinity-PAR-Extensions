using System.Collections.Generic;
using System.Text.Json.Serialization;
using Progress.Sitefinity.AgenticRAGConnector.Clients.Models.Requests;

namespace SitefinityPar.Extensions.Services.Chat.Models
{
    /// <summary>
    /// The connector's AskRequest plus PAR's extra_context field. The connector serializes the request by its
    /// runtime type, so this field is sent to /ask unchanged.
    /// </summary>
    public class DatedAskRequest : AskRequest
    {
        [JsonPropertyName("extra_context")]
        public List<string> ExtraContext { get; set; }
    }
}
