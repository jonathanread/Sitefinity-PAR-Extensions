using Progress.Sitefinity.AgenticRAGConnector.Clients.Models.Requests;
using Progress.Sitefinity.AgenticRAGConnector.Configuration;
using Progress.Sitefinity.AgenticRAGConnector.Controllers;
using SitefinityPar.Extensions.Services.Chat;
using SitefinityPar.Extensions.Services.Chat.Clients;
using SitefinityPar.Extensions.Services.Chat.Models;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Web.Http;
using Telerik.Sitefinity.Abstractions;
using Telerik.Sitefinity.Configuration;

namespace SitefinityPar.Extensions.Services.Controllers
{
    public class CustomChatController : AgenticRagController
    {
        private static readonly SearchConfigurationService SearchConfigurations =
            new SearchConfigurationService(AgenticRagHttpClient.Shared);
        private static readonly PredictionService Predictions =
            new PredictionService(AgenticRagHttpClient.Shared);

        /// <summary>
        /// Uses predict/chat to select a search configuration, then delegates answering to Sitefinity.
        /// </summary>
        /// <remarks>
        /// Loads the requested search configuration from the account knowledge-box details,
        /// caching successful responses per account and knowledge box for the configured duration
        /// (five minutes by default). If its routing is enabled, prediction selects one of its configured destinations;
        /// otherwise the requested configuration is sent directly to base.Chat.
        /// The POST body remains the standard AskRequest; cancellation is handled server-side.
        /// Outbound requests share a bounded connection pool.
        /// </remarks>
        [HttpPost]
        public async Task<HttpResponseMessage> CustomChat(DatedAskRequest request)
        {
            if (!ModelState.IsValid)
            {
                return Request.CreateErrorResponse(HttpStatusCode.BadRequest, ModelState);
            }

            if (request == null || string.IsNullOrWhiteSpace(request.Query) ||
                string.IsNullOrWhiteSpace(request.KnowledgeBoxName))
            {
                return Request.CreateErrorResponse(HttpStatusCode.BadRequest,
                    "A query and knowledgeBoxName are required.");
            }

            var agenticRagConfig = Config.Get<AgenticRAGConfig>();
            KnowledgeBoxSettings knowledgeBox;
            if (!agenticRagConfig.KnowledgeBoxes.TryGetValue(request.KnowledgeBoxName, out knowledgeBox))
            {
                return Request.CreateErrorResponse(HttpStatusCode.BadRequest,
                    "The requested knowledge box is not configured in Sitefinity.");
            }

            var disconnectToken = HttpContext.Current == null
                ? CancellationToken.None
                : HttpContext.Current.Response.ClientDisconnectedToken;

            if (!string.IsNullOrWhiteSpace(request.ConfigurationName))
            {
                var accountId = ConfigurationManager.AppSettings["AgenticRAGAccountId"];
                ChatEndpoints endpoints;
                if (!ChatEndpoints.TryCreate(knowledgeBox.BaseUrl, accountId, knowledgeBox.KnowledgeBoxId, out endpoints) ||
                    string.IsNullOrWhiteSpace(knowledgeBox.KnowledgeBoxToken))
                {
                    Log.Write("Custom chat requires a valid Agentic RAG base URL, account ID, knowledge box ID and token.",
                        ConfigurationPolicy.ErrorLog);
                    return Request.CreateErrorResponse(HttpStatusCode.ServiceUnavailable,
                        "The Agentic RAG connection is not configured correctly.");
                }

                try
                {
                    var configuration = await SearchConfigurations.GetAsync(endpoints.KnowledgeBoxDetails,
                        knowledgeBox.KnowledgeBoxToken, request.ConfigurationName, disconnectToken);
                    var answeringConfigurationName = request.ConfigurationName;
                    if (configuration.UseRouting)
                    {
                        answeringConfigurationName = await Predictions.SelectConfigurationAsync(endpoints.Prediction,
                            knowledgeBox.KnowledgeBoxToken, request, configuration, disconnectToken);
                    }

                    ChatRequestPreparationService.ApplyAnsweringConfiguration(request, configuration,
                        answeringConfigurationName, disconnectToken);
                }
                catch (OperationCanceledException) when (!disconnectToken.IsCancellationRequested)
                {
                    Log.Write("The Agentic RAG configuration or prediction request timed out.", ConfigurationPolicy.ErrorLog);
                    return Request.CreateErrorResponse(HttpStatusCode.GatewayTimeout,
                        "The Agentic RAG request timed out.");
                }
                catch (KeyNotFoundException exception)
                {
                    Log.Write(exception, ConfigurationPolicy.ErrorLog);
                    return Request.CreateErrorResponse(HttpStatusCode.BadRequest,
                        "The requested search configuration was not found in the knowledge box.");
                }
                catch (HttpRequestException exception)
                {
                    Log.Write(exception, ConfigurationPolicy.ErrorLog);
                    return Request.CreateErrorResponse(HttpStatusCode.BadGateway,
                        "The Agentic RAG configuration or prediction request failed.");
                }
                catch (InvalidDataException exception)
                {
                    Log.Write(exception, ConfigurationPolicy.ErrorLog);
                    return Request.CreateErrorResponse(HttpStatusCode.BadGateway,
                        "The Agentic RAG configuration or routing response is invalid.");
                }
                catch (JsonException exception)
                {
                    Log.Write(exception, ConfigurationPolicy.ErrorLog);
                    return Request.CreateErrorResponse(HttpStatusCode.BadGateway,
                        "The Agentic RAG configuration or prediction response is invalid.");
                }
            }

            disconnectToken.ThrowIfCancellationRequested();
            // PAR's prompts expect the current date as runtime context; the connector has no field for it.
            request.ExtraContext = new List<string> { CurrentDateContext() };
            return await base.Chat(request);
        }


        private static string CurrentDateContext()
        {
            var now = DateTime.UtcNow;
            return "Current date: " + now.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture) + " (UTC).";
        }
    }
}
