using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Micros.Ops.Extensibility;
using Micros.PosCore.Extensibility.DataStore.DbRecords;
using Newtonsoft.Json;
using RunParty.Contracts;

namespace RunPartyExt.Services
{
    /// <summary>
    /// Reads both RunParty JSON files (Menus &amp; Events) from global Simphony EMC Content
    /// (Setup -> Visual -> Content) and resolves menu item names from the local Simphony DataStore.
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
            if (_app.DataStore == null)
            {
                return null;
            }

            var rvcId = _app.OpsContext.RvcID;

            // Read from global EMC Content (Setup -> Visual -> Content)
            var globalContent = _app.DataStore.ReadContentByName(rvcId, contentKey);
            if (globalContent == null)
            {
                var allContent = _app.DataStore.ReadAllContent(rvcId);
                if (allContent != null)
                {
                    globalContent = allContent.FirstOrDefault(c =>
                        c != null &&
                        (string.Equals(c.Name?.Trim(), contentKey, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(c.Description?.ToString()?.Trim(), contentKey, StringComparison.OrdinalIgnoreCase)));
                }
            }

            if (globalContent != null)
            {
                var globalPayload = ExtractContentText(globalContent.ContentData, globalContent.ContentDataID);
                if (!string.IsNullOrWhiteSpace(globalPayload))
                {
                    _app.Logger?.LogAlways($"[RunPartyExt] Loaded '{contentKey}' from global EMC Content (ID {globalContent.ContentID}).");
                    return globalPayload;
                }
            }

            return null;
        }

        private string ExtractContentText(DbContentData contentData, DbKey.ContentDataID contentDataId)
        {
            var data = contentData;
            if ((data == null || (string.IsNullOrWhiteSpace(data.DataText) && (data.DataBlob == null || data.DataBlob.Length == 0)))
                && contentDataId != null
                && _app.DataStore != null)
            {
                data = _app.DataStore.ReadContentDataByID(contentDataId);
            }

            if (data == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(data.DataText))
            {
                return data.DataText.Trim('\uFEFF', '\0');
            }

            if (data.DataBlob != null && data.DataBlob.Length > 0)
            {
                return DecodeContentBytes(data.DataBlob);
            }

            return null;
        }

        private static string DecodeContentBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }

            // Explicit BOM detection
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Trim('\uFEFF', '\0');
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2).Trim('\uFEFF', '\0');
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2).Trim('\uFEFF', '\0');
            }

            // Heuristic detection for BOM-less UTF-16 (Simphony EMC stores text DataBlob as UTF-16 LE)
            if (bytes.Length >= 2 && bytes.Length % 2 == 0)
            {
                var samplePairs = Math.Min(bytes.Length / 2, 64);
                var evenZeros = 0;
                var oddZeros = 0;
                for (var i = 0; i < samplePairs; i++)
                {
                    if (bytes[i * 2] == 0x00)
                    {
                        evenZeros++;
                    }

                    if (bytes[i * 2 + 1] == 0x00)
                    {
                        oddZeros++;
                    }
                }

                if (oddZeros > samplePairs / 4 && oddZeros > evenZeros * 2)
                {
                    return Encoding.Unicode.GetString(bytes).Trim('\uFEFF', '\0');
                }

                if (evenZeros > samplePairs / 4 && evenZeros > oddZeros * 2)
                {
                    return Encoding.BigEndianUnicode.GetString(bytes).Trim('\uFEFF', '\0');
                }
            }

            return Encoding.UTF8.GetString(bytes).Trim('\uFEFF', '\0');
        }
    }
}
