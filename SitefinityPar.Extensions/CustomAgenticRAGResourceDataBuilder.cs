using Progress.Sitefinity.AgenticRAGConnector.Clients.Models;
using Progress.Sitefinity.AgenticRAGConnector.Publishing;
using SitefinityPar.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using Telerik.Sitefinity.Configuration;
using Telerik.Sitefinity.Publishing;
using Telerik.Sitefinity.Publishing.Model;
using Telerik.Sitefinity.Publishing.PublishingPoints;

namespace SitefinityPar.Extensions
{
    public class CustomAgenticRAGResourceDataBuilder : AgenticRAGResourceDataBuilder
    {
        public override AgenticRAGIndexingResourceData Build(WrapperObject wrapperObject, string itemSlug, IEnumerable<SearchIndexAdditionalField> additionalFields)
        {
            var originalMappings = wrapperObject.MappingSettings;
            var excludedFields = Config.Get<AgenticRAGExtensionsConfig>().DoNotIngestInSfContent;
            wrapperObject.MappingSettings = FilterMappings(originalMappings, excludedFields);
            try
            {
                return base.Build(wrapperObject, itemSlug, additionalFields);
            }
            finally
            {
                wrapperObject.MappingSettings = originalMappings;
            }
        }

        private static MappingSettings FilterMappings(MappingSettings originalMappings, string excludedFields)
        {
            var fields = new HashSet<string>(
                (excludedFields ?? string.Empty).Split(',').Select(field => field.Trim()).Where(field => field.Length > 0),
                StringComparer.OrdinalIgnoreCase);
            if (fields.Count == 0)
            {
                return originalMappings;
            }

            var filteredMappings = (MappingSettings)originalMappings.Clone();
            var mappings = filteredMappings.Mappings;
            var matches = mappings.Where(mapping => fields.Contains(mapping.DestinationPropertyName)).ToList();
            foreach (var mapping in matches)
            {
                mappings.Remove(mapping);
            }

            return filteredMappings;
        }
    }
}
