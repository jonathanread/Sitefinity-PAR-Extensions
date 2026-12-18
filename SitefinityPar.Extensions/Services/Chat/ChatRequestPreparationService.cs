using Progress.Sitefinity.AgenticRAGConnector.Clients.Models.Query;
using Progress.Sitefinity.AgenticRAGConnector.Clients.Models.Requests;
using SitefinityPar.Extensions.Services.Chat.Models;
using SitefinityPar.Extensions.Services.Chat.Serialization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace SitefinityPar.Extensions.Services.Chat
{
    internal static class ChatRequestPreparationService
    {
        public static string AddDateContext(string query, DateTime localNow)
        {
            return "Today is " + localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
                " (server local date). When relevant to the question, use this date to interpret relative " +
                "time references and assess whether information is past, ongoing, current, or upcoming, " +
                "regardless of the subject. Consider the dates and time periods in the available sources; " +
                "do not assume older information is still current or describe something that has ended as " +
                "upcoming. If a relevant date or whether information is current cannot be verified, " +
                "acknowledge the uncertainty rather than guessing. Respect the question's requested time " +
                "frame and do not exclude relevant information solely because of its date unless that " +
                "time frame requires it. If time is not relevant, answer without imposing a date restriction." +
                "\n\nQuestion: " + query;
        }

        public static void ApplyAnsweringConfiguration(AskRequest request, SearchConfiguration configuration,
            string configurationName, CancellationToken cancellationToken)
        {
            var destinationFilter = SearchConfigurationFilterParser.Parse(configuration, configurationName);
            cancellationToken.ThrowIfCancellationRequested();

            request.ConfigurationName = configurationName;
            if (configuration.UseRouting)
            {
                request.RagStrategies = null;
                request.FilterExpression = destinationFilter;
                request.Prompt = null;
            }
            else if (destinationFilter != null)
            {
                request.FilterExpression = request.FilterExpression?.FieldFilter == null
                    ? destinationFilter
                    : new AgenticRAGFilterExpression
                    {
                        FieldFilter = new AgenticRAGBaseFilter
                        {
                            And = new List<AgenticRAGBaseFilter> { request.FilterExpression.FieldFilter, destinationFilter.FieldFilter }
                        }
                    };
            }
        }
    }
}
