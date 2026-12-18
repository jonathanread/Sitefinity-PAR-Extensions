# Sitefinity PAR Extensions

This repository contains a Sitefinity extension and a Sitefinity web application project used to host and run it. The extension adds a custom chat endpoint that can optionally route questions to a search configuration selected by Agentic RAG.

## Projects

- **`SitefinityPar.Extensions`** — .NET Framework 4.8 class library. It registers the custom chat routes and implements the request validation, Agentic RAG configuration lookup, optional prediction-based routing, and handoff to the Sitefinity Agentic RAG controller.
- **`SitefinityWebApp`** — Sitefinity web application project that provides the host application and its Sitefinity configuration.

Both projects are included in `PAR Extensions SitefinityWebApp.slnx` at the repository root.

## Chat flow

At application startup, the extension registers these routes:

- `POST /api/default/AgenticRag/Chat`
- `/customchat/chat`

The endpoint accepts the Agentic RAG connector's standard `AskRequest` and processes it in this order:

1. Validate the query and knowledge box.
2. If `configurationName` is nonempty, load the requested search configuration from the account's knowledge-box details. Successful responses are cached per account and knowledge box, so different configuration names share the same response. Each request selects its configuration from that response. The cache duration is set by `AgenticRAGSearchConfigurationCacheDurationMinutes` (default: five minutes). When `configurationName` is empty, skip configuration retrieval and routing.
3. For a retrieved configuration with routing enabled, call Agentic RAG `predict/chat` using the question, chat history and routing rules. The selected name must match a rule destination or the requested router configuration itself. If routing is disabled, skip prediction and keep the requested configuration.
4. When a configuration was retrieved, apply its saved filter. Add the current UTC date as additional context, then delegate the request to the connector's `Chat` implementation. Routing uses the original question.

### Date context

Immediately before the answering request is delegated, the extension adds a current-date context item in the format `Current date: <weekday>, <month> <day>, <year> (UTC).` The date is read directly from UTC when the answering request is prepared.

For any subject where time is relevant, the instructions ask the model to interpret relative dates, consider source dates and time periods, distinguish past, ongoing, current and upcoming information, and acknowledge relevant uncertainty. They also ask it to respect the requested time frame without excluding relevant information based solely on its date, or imposing a date restriction when time is irrelevant. The context explicitly identifies its date as UTC.

This is LLM guidance, not a date filter: it does not guarantee that retrieved information or answers are current. The added context may affect the generated answer; the earlier routing prediction receives the original question.

### Filters and request preparation

The saved filter is applied whether routing is enabled or disabled. Without routing, a saved field filter is combined with a widget-supplied field filter using AND; if there is no saved filter, the widget filter is left unchanged. With routing, the answering configuration's filter replaces the widget filter, and the request's prompt and RAG strategies are cleared so they do not carry over from the original configuration. This also applies when prediction selects the router configuration itself.

For a search-box configuration, the saved preselected filter expression is used when preselected filters are enabled. For an API configuration without a search-box definition, the saved `filter_expression` is used. The connector supports only certain field filters. Unsupported filter expressions (including paragraph filters, legacy preselected filters, and `created` date filters) are rejected rather than silently ignored. The connector currently supports `modified` date filters, but does not expose a `created` date filter type. Changes to destination filters take effect when the knowledge-box configuration cache expires.

### Implementation and errors

`CustomChatController` coordinates validation, configuration lookup, optional prediction and the final handoff. `ChatEndpoints` validates and builds the knowledge-box and prediction endpoints; `SearchConfigurationService` handles configuration lookup and caching; `PredictionService` selects and validates a destination; and `ChatRequestPreparationService` applies the selected configuration and its filter and adds date context. The serialization helpers build prediction requests and parse configuration, prediction and filter responses.

Invalid requests or missing configurations return HTTP 400. Invalid connection settings return 503; upstream request failures or invalid configuration, routing or prediction responses return 502; and upstream timeouts return 504. Client disconnects cancel the configuration and prediction work. These responses describe failures before delegation; the connector handles the chat response itself.

Outbound configuration and prediction requests use the configured knowledge-box service token, are limited to a two-minute timeout, and share a bounded connection pool.

## Configuration

Configure the Agentic RAG connection in Sitefinity before using the endpoint:

1. Configure a knowledge box in Sitefinity with its base URL, knowledge-box ID, and service token.
2. Set the `AgenticRAGAccountId` application setting in the host application's `Web.config` to the corresponding account GUID.
3. Optionally set `AgenticRAGSearchConfigurationCacheDurationMinutes` in `Web.config` to a positive whole number of minutes; if omitted, the cache duration is five minutes.
4. Create the requested search configuration in that knowledge box. Configure routing rules there if prediction-based routing is desired.

Do not commit service tokens or other credentials to source control. The extension expects an HTTPS Agentic RAG base URL.

### Ingestion field exclusions

The host registers `AgenticRAGExtensionsConfig` during Sitefinity initialization. Deploy both the host and extension assemblies and restart the application, then open **Administration > Settings > Advanced > AgenticRAGExtensions**. Set **Do not ingest in Sitefinity content** to a comma-separated list of destination mapping field names, such as `Categories,Tags`. Names are matched case-insensitively; surrounding whitespace and empty entries are ignored. The default is `Categories,Tags` to preserve the previous builder behavior. Clear the setting to exclude no mappings.

The custom resource data builder applies this list to all knowledge boxes; it does not identify individual boxes. It removes matching destination mappings for the indexing build, not arbitrary fields supplied independently of the mappings. Existing indexed resources may need to be reindexed for changes to take effect.

The previous `Knowledge boxes` collection is no longer supported. Before upgrading an environment with saved per-box entries, record their field lists, remove the old collection using the configuration storage used by that environment, and set the new global field list. If the earlier derived `ExtendedKnowledgeBoxSettings` type was configured in `AgenticRAGConfig.config`, remove its `type:this` and `doNotIngestInSfContent` attributes there as well.

## Requirements and build

- .NET Framework 4.8 and a compatible Sitefinity installation.
- Sitefinity and Agentic RAG connector packages restored from the configured NuGet sources. The extension's package sources are listed in `SitefinityPar.Extensions/nuget.config`.
- Visual Studio with support for `.slnx` solutions, or MSBuild/NuGet tooling compatible with the legacy project files.

Open `PAR Extensions SitefinityWebApp.slnx` from the repository root, restore NuGet packages, and build the solution. Deploy the extension assembly with the Sitefinity host application using the deployment process for your Sitefinity environment.
