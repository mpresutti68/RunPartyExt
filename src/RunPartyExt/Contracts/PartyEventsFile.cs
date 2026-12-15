using System;
using System.Collections.Generic;

namespace RunParty.Contracts
{
    /// <summary>
    /// JSON File #2 uploaded manually to Simphony EMC Extension Application Content.
    /// Defines sold restaurant events referencing a menu from File #1 (RunPartyMenus).
    /// </summary>
    public class PartyEventsFile
    {
        public const string CurrentSchemaVersion = "1.0";
        public const string DefaultEmcContentKey = "RunPartyEvents";

        public string SchemaVersion { get; set; } = CurrentSchemaVersion;

        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;

        public List<PartyEvent> Events { get; set; } = new List<PartyEvent>();
    }
}
