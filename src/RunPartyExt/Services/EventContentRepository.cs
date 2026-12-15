using System;
using System.Collections.Generic;
using Micros.Ops.Extensibility;
using Newtonsoft.Json;
using RunParty.Contracts;

namespace RunPartyExt.Services
{
    /// <summary>
    /// Reads both RunParty JSON files (Menus &amp; Events) from Simphony EMC Extension Application Content
    /// and resolves menu item names from the local Simphony DataStore.
    /// Cross-platform compatible with Windows and Android POS clients.
    /// </summary>
    internal sealed class EventContentRepository
    {
        private readonly OpsExtensibilityApplication _app;

        public EventContentRepository(OpsExtensibilityApplication app)
        {
            _app = app ?? throw new ArgumentNullException(nameof(app));
        }

        public PartyMenusFile LoadMenusFile(string contentKey)
        {
            var rawJson = ReadRawContentText(contentKey);
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                _app.Logger?.LogAlways($"[RunPartyExt] EMC menus content key '{contentKey}' is empty or not found.");
                return null;
            }

            return JsonConvert.DeserializeObject<PartyMenusFile>(rawJson);
        }

        public PartyEventsFile LoadEventsFile(string contentKey)
        {
            var rawJson = ReadRawContentText(contentKey);
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                _app.Logger?.LogAlways($"[RunPartyExt] EMC events content key '{contentKey}' is empty or not found.");
                return null;
            }

            return JsonConvert.DeserializeObject<PartyEventsFile>(rawJson);
        }

        /// <summary>
        /// Builds a lookup dictionary (ObjectNumber -> Name) from Simphony DataStore Menu Item Masters
        /// so POS dialogs show human-readable dish names even though the JSON stores only item codes.
        /// </summary>
        public Dictionary<long, string> LoadMenuItemNamesLookup()
        {
            var lookup = new Dictionary<long, string>();
            if (_app.DataStore == null)
            {
                return lookup;
            }

            try
            {
                var masters = _app.DataStore.ReadAllMenuItemMasters();
                if (masters == null)
                {
                    return lookup;
                }

                foreach (var master in masters)
                {
                    if (master == null || master.ObjectNumber <= 0)
                    {
                        continue;
                    }

                    var name = master.Name != null ? master.Name.ToString() : string.Empty;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        lookup[master.ObjectNumber] = name.Trim();
                    }
                }
            }
            catch (Exception ex)
            {
                _app.Logger?.LogAlways($"[RunPartyExt] Unable to load menu item names from DataStore: {ex.Message}");
            }

            return lookup;
        }

        private string ReadRawContentText(string contentKey)
        {
            var rvcId = _app.OpsContext.RvcID;

            if (_app.AppContent != null)
            {
                var text = _app.AppContent.ReadDatastoreText(rvcId, contentKey);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }

                text = _app.AppContent.ReadDatastoreText(contentKey);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }

            if (_app.DataStore != null && !string.IsNullOrWhiteSpace(_app.ApplicationName))
            {
                return _app.DataStore.ReadExtensionApplicationContentTextByNameKey(
                    rvcId,
                    _app.ApplicationName,
                    contentKey);
            }

            return null;
        }
    }
}
