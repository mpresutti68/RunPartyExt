using System;
using System.Linq;
using Micros.Ops.Extensibility;
using Micros.PosCore.Extensibility.Ops;
using Newtonsoft.Json;
using RunParty.Contracts;

namespace RunPartyExt.Services
{
    /// <summary>
    /// Persists and reads <see cref="CheckEventState"/> inside the open Simphony Check's
    /// Extension Data (<c>OpsContext.Check.ExtensibilityDetail</c>).
    /// </summary>
    internal sealed class CheckExtensionStateService
    {
        private const string FallbackAppName = "RunPartyExt";
        private readonly OpsExtensibilityApplication _app;

        public CheckExtensionStateService(OpsExtensibilityApplication app)
        {
            _app = app ?? throw new ArgumentNullException(nameof(app));
        }

        private string EffectiveAppName =>
            string.IsNullOrWhiteSpace(_app.ApplicationName) ? FallbackAppName : _app.ApplicationName;

        public bool HasEventState()
        {
            return TryLoadState() != null;
        }

        public CheckEventState TryLoadState()
        {
            var check = _app.OpsContext?.Check;
            var extDetail = check?.ExtensibilityDetail;
            if (extDetail == null)
            {
                return null;
            }

            var records = extDetail.Find(EffectiveAppName, CheckEventState.ExtensionDataName);
            if (records == null || records.Count == 0)
            {
                return null;
            }

            for (var i = records.Count - 1; i >= 0; i--)
            {
                if (records[i] is ExtensibilityDataDetail detail && !string.IsNullOrWhiteSpace(detail.StringData))
                {
                    try
                    {
                        return JsonConvert.DeserializeObject<CheckEventState>(detail.StringData);
                    }
                    catch (Exception ex)
                    {
                        _app.Logger?.LogAlways($"[RunPartyExt] Failed to deserialize CheckEventState: {ex.Message}");
                    }
                }
            }

            return null;
        }

        public bool SaveState(CheckEventState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            var check = _app.OpsContext?.Check;
            var extDetail = check?.ExtensibilityDetail;
            if (extDetail == null)
            {
                _app.Logger?.LogAlways("[RunPartyExt] Cannot save CheckEventState: Check or ExtensibilityDetail is null.");
                return false;
            }

            var json = JsonConvert.SerializeObject(state);
            var displayText = BuildCheckNoteDisplayText(state);
            var existing = extDetail.Find(EffectiveAppName, CheckEventState.ExtensionDataName);

            if (existing != null && existing.Count > 0)
            {
                extDetail.Update(EffectiveAppName, displayText, CheckEventState.ExtensionDataName, json);
            }
            else
            {
                extDetail.Add(EffectiveAppName, displayText, CheckEventState.ExtensionDataName, json);
            }

            return true;
        }

        private static string BuildCheckNoteDisplayText(CheckEventState state)
        {
            var kitchenSold = state.KitchenCourses?
                .SelectMany(c => c.Items ?? Enumerable.Empty<CheckCourseItemState>())
                .Sum(i => Math.Max(0, i.SoldQuantity)) ?? 0;

            var kitchenRemaining = state.KitchenCourses?
                .SelectMany(c => c.Items ?? Enumerable.Empty<CheckCourseItemState>())
                .Sum(i => i.RemainingQuantity) ?? 0;

            var bevandeSold = state.Bevande?.Sum(i => Math.Max(0, i.SoldQuantity)) ?? 0;
            var bevandeRemaining = state.Bevande?.Sum(i => i.RemainingQuantity) ?? 0;

            var totalSold = kitchenSold + bevandeSold;
            var totalRemaining = kitchenRemaining + bevandeRemaining;

            var note = $"RunParty: {state.Description} | Menu #{state.MenuNumber} ({state.ParticipantsCount} pax) | Residui: {totalRemaining}/{totalSold}";
            return note.Length <= 120 ? note : note.Substring(0, 120);
        }
    }
}
