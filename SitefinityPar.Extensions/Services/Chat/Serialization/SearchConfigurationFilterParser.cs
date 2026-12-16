using Progress.Sitefinity.AgenticRAGConnector.Clients.Models.Query;
using SitefinityPar.Extensions.Services.Chat.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SitefinityPar.Extensions.Services.Chat.Serialization
{
    internal static class SearchConfigurationFilterParser
    {
        public static AgenticRAGFilterExpression Parse(SearchConfiguration configuration, string name)
        {
            KnowledgeBoxDetails.Configuration destination = null;
            foreach (var item in configuration.Configurations)
            {
                if (item != null && string.Equals(item.Id, name, StringComparison.Ordinal))
                {
                    destination = item;
                    break;
                }
            }

            if (destination == null)
                throw new InvalidDataException("The routed search configuration was not found.");

            JsonElement expression;
            var searchBox = destination.SearchBox;
            if (searchBox.ValueKind == JsonValueKind.Object)
            {
                JsonElement enabled;
                if (!searchBox.TryGetProperty("setPreselectedFilters", out enabled) || enabled.ValueKind == JsonValueKind.False)
                    return null;
                if (enabled.ValueKind != JsonValueKind.True)
                    throw new InvalidDataException("The destination has invalid preselected filter settings.");

                JsonElement legacy;
                if (searchBox.TryGetProperty("preselectedFilters", out legacy) &&
                    legacy.ValueKind != JsonValueKind.Null && legacy.ValueKind != JsonValueKind.Undefined)
                {
                    if (legacy.ValueKind != JsonValueKind.String)
                        throw new InvalidDataException("The destination has invalid preselected filters.");
                    if (!string.IsNullOrEmpty(legacy.GetString()))
                        throw new InvalidDataException("The destination uses legacy preselected filters which the connector cannot apply as a filter expression.");
                }

                if (!searchBox.TryGetProperty("preselectedFilterExpression", out expression) ||
                    expression.ValueKind == JsonValueKind.Null)
                    return null;
                if (expression.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("The destination filter expression must be a JSON string.");
                var text = expression.GetString();
                if (string.IsNullOrWhiteSpace(text))
                    return null;
                return ParseExpression(text);
            }

            if (searchBox.ValueKind != JsonValueKind.Undefined && searchBox.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("The destination search box is invalid.");

            if (destination.Value.ValueKind == JsonValueKind.Object)
            {
                JsonElement config;
                if (!destination.Value.TryGetProperty("config", out config) || config.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("The destination API configuration is invalid.");
                if (config.TryGetProperty("filter_expression", out expression) && expression.ValueKind != JsonValueKind.Null)
                    return ParseExpression(expression);
            }
            else if (destination.Value.ValueKind != JsonValueKind.Undefined && destination.Value.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("The destination API configuration is invalid.");

            return null;
        }

        private static readonly JsonSerializerOptions FilterOptions = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };

        private static AgenticRAGFilterExpression ParseExpression(JsonElement expression)
        {
            var definition = JsonSerializer.Deserialize<FilterExpressionDefinition>(expression.GetRawText(), FilterOptions);
            if (definition?.Field == null)
                throw new InvalidDataException("The destination filter expression requires a field filter.");

            return new AgenticRAGFilterExpression { FieldFilter = ParseField(definition.Field) };
        }

        private static AgenticRAGFilterExpression ParseExpression(string expression)
        {
            var definition = JsonSerializer.Deserialize<FilterExpressionDefinition>(expression, FilterOptions);
            if (definition?.Field == null)
                throw new InvalidDataException("The destination filter expression requires a field filter.");

            return new AgenticRAGFilterExpression { FieldFilter = ParseField(definition.Field) };
        }

        private static AgenticRAGBaseFilter ParseField(FilterNodeDefinition field)
        {
            if (field == null)
                throw new InvalidDataException("A destination field filter must be an object.");

            var logicalOperators = (field.And != null ? 1 : 0) + (field.Or != null ? 1 : 0) +
                (field.Not != null ? 1 : 0);
            if (logicalOperators > 0)
            {
                ValidateLeaf(field);
                if (logicalOperators != 1)
                    throw new InvalidDataException("A destination logical filter must use exactly one operator.");
                if (field.And != null)
                {
                    if (field.And.Count == 0)
                        throw new InvalidDataException("A destination AND filter cannot be empty.");
                    return new AgenticRAGBaseFilter { And = ParseChildren(field.And) };
                }
                if (field.Or != null)
                {
                    if (field.Or.Count == 0)
                        throw new InvalidDataException("A destination OR filter cannot be empty.");
                    return new AgenticRAGBaseFilter { Or = ParseChildren(field.Or) };
                }
                return new AgenticRAGBaseFilter { Not = ParseField(field.Not) };
            }

            if (string.IsNullOrWhiteSpace(field.Prop))
                throw new InvalidDataException("A destination field filter has no valid type.");

            if (string.Equals(field.Prop, "created", StringComparison.Ordinal))
                throw new InvalidDataException("The destination uses a created-date filter, which this Sitefinity connector version cannot represent.");

            var json = JsonSerializer.Serialize(field, FilterOptions);
            using (var input = JsonDocument.Parse(json))
            {
                foreach (JsonDerivedTypeAttribute registration in typeof(AgenticRAGBaseFilter).GetCustomAttributes(typeof(JsonDerivedTypeAttribute), false))
                {
                    var candidate = (AgenticRAGBaseFilter)JsonSerializer.Deserialize(json, registration.DerivedType);
                    using (var serialized = JsonDocument.Parse(JsonSerializer.Serialize(candidate, typeof(AgenticRAGBaseFilter))))
                    {
                        var seen = new HashSet<string>(StringComparer.Ordinal);
                        var matches = true;
                        foreach (var property in input.RootElement.EnumerateObject())
                        {
                            JsonElement actual;
                            if (!seen.Add(property.Name) || !serialized.RootElement.TryGetProperty(property.Name, out actual) ||
                                property.Value.ValueKind != actual.ValueKind || property.Value.ToString() != actual.ToString())
                            {
                                matches = false;
                                break;
                            }
                        }
                        if (!matches)
                            continue;
                        foreach (var property in serialized.RootElement.EnumerateObject())
                        {
                            if (!seen.Contains(property.Name) && property.Value.ValueKind != JsonValueKind.Null &&
                                !(property.Name == "only_primary" && property.Value.ValueKind == JsonValueKind.False))
                            {
                                matches = false;
                                break;
                            }
                        }
                        if (matches)
                            return candidate;
                    }
                }
            }
            throw new InvalidDataException("The destination contains a field filter the Sitefinity connector cannot represent.");
        }

        private static List<AgenticRAGBaseFilter> ParseChildren(List<FilterNodeDefinition> children)
        {
            var filters = new List<AgenticRAGBaseFilter>();
            foreach (var child in children)
                filters.Add(ParseField(child));
            return filters;
        }

        private static void ValidateLeaf(FilterNodeDefinition field, params string[] allowedProperties)
        {
            if (field.Prop != null && !IsAllowed("prop", allowedProperties) ||
                field.Type != null && !IsAllowed("type", allowedProperties) ||
                field.Name != null && !IsAllowed("name", allowedProperties) ||
                field.Prefix != null && !IsAllowed("prefix", allowedProperties) ||
                field.Since != null && !IsAllowed("since", allowedProperties) ||
                field.Until != null && !IsAllowed("until", allowedProperties) ||
                field.Labelset != null && !IsAllowed("labelset", allowedProperties) ||
                field.Label != null && !IsAllowed("label", allowedProperties) ||
                field.Language != null && !IsAllowed("language", allowedProperties) ||
                field.OnlyPrimary.HasValue && !IsAllowed("only_primary", allowedProperties) ||
                field.Field != null && !IsAllowed("field", allowedProperties) ||
                field.Value != null && !IsAllowed("value", allowedProperties) ||
                field.Id != null && !IsAllowed("id", allowedProperties) ||
                field.Tag != null && !IsAllowed("tag", allowedProperties))
                throw new InvalidDataException("A destination field filter contains properties that do not match its type.");
        }

        private static bool IsAllowed(string property, string[] allowedProperties)
        {
            foreach (var allowedProperty in allowedProperties)
            {
                if (string.Equals(property, allowedProperty, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private sealed class FilterExpressionDefinition
        {
            [JsonPropertyName("field")]
            public FilterNodeDefinition Field { get; set; }
        }

        private sealed class FilterNodeDefinition
        {
            [JsonPropertyName("and")]
            public List<FilterNodeDefinition> And { get; set; }

            [JsonPropertyName("or")]
            public List<FilterNodeDefinition> Or { get; set; }

            [JsonPropertyName("not")]
            public FilterNodeDefinition Not { get; set; }

            [JsonPropertyName("prop")]
            public string Prop { get; set; }

            [JsonPropertyName("type")]
            public string Type { get; set; }

            [JsonPropertyName("name")]
            public string Name { get; set; }

            [JsonPropertyName("prefix")]
            public string Prefix { get; set; }

            [JsonPropertyName("since")]
            public string Since { get; set; }

            [JsonPropertyName("until")]
            public string Until { get; set; }

            [JsonPropertyName("labelset")]
            public string Labelset { get; set; }

            [JsonPropertyName("label")]
            public string Label { get; set; }

            [JsonPropertyName("language")]
            public string Language { get; set; }

            [JsonPropertyName("only_primary")]
            public bool? OnlyPrimary { get; set; }

            [JsonPropertyName("field")]
            public string Field { get; set; }

            [JsonPropertyName("value")]
            public string Value { get; set; }

            [JsonPropertyName("id")]
            public string Id { get; set; }

            [JsonPropertyName("tag")]
            public string Tag { get; set; }
        }
    }
}
