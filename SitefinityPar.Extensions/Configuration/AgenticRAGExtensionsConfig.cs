using System.Configuration;
using Telerik.Sitefinity.Configuration;
using Telerik.Sitefinity.Localization;

namespace SitefinityPar.Extensions.Configuration
{
    public class AgenticRAGExtensionsConfig : ConfigSection
    {
        [ConfigurationProperty("doNotIngestInSfContent", DefaultValue = "")]
        [ObjectInfo(Title = "Do not ingest in Sitefinity content", Description = "Comma-separated destination mapping field names to exclude from Sitefinity content for all knowledge boxes.")]
        public string DoNotIngestInSfContent
        {
            get { return (string)this["doNotIngestInSfContent"]; }
            set { this["doNotIngestInSfContent"] = value; }
        }
    }
}
