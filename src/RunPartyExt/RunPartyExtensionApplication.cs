using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Micros.Ops;
using Micros.Ops.Extensibility;
using Micros.PosCore.Extensibility;
using RunParty.Contracts;
using RunPartyExt.Services;

namespace RunPartyExt
{
    /// <summary>
    /// Cross-platform (Windows &amp; Android) Simphony Extension Application for RunParty.
    /// Reads two EMC Content JSON files (Menus &amp; Events), opens the event check,
    /// stores per-course sold/remaining quantities in Check Extension Data, and guides
    /// the POS operator when ringing up course dishes.
    /// </summary>
    public sealed class RunPartyExtensionApplication : OpsExtensibilityApplication
    {
        private readonly EventContentRepository _contentRepository;
        private readonly CheckExtensionStateService _stateService;
        private readonly PosCheckService _posCheckService;

        public RunPartyExtensionApplication(IExecutionContext context)
            : base(context)
        {
            _contentRepository = new EventContentRepository(this);
            _stateService = new CheckExtensionStateService(this);
            _posCheckService = new PosCheckService(this, _stateService);
        }

        /// <summary>
        /// Main EMC button entry point (0 parameters, uses default keys "RunPartyMenus" and "RunPartyEvents").
        /// - If the current open check already has a RunParty event in Check Extension Data,
        ///   opens the course ordering flow directly.
        /// - Otherwise loads RunPartyMenus + RunPartyEvents from EMC, lets the operator select
        ///   an event, opens the check, posts (MenuItemCode x ParticipantsCount), and writes
        ///   course quantities into Check Extension Data.
        /// </summary>
        [ExtensibilityMethod]
        public void OpenPartyEvent()
        {
            OpenPartyEventCore(null);
        }

        /// <summary>
        /// Alternative EMC button entry point accepting custom content keys via button argument:
        /// "MenusKey;EventsKey" (defaults to "RunPartyMenus;RunPartyEvents").
        /// </summary>
        [ExtensibilityMethod]
        public void OpenPartyEventWithKeys(object contentKeys)
        {
            OpenPartyEventCore(contentKeys?.ToString());
        }

        private void OpenPartyEventCore(string contentKeys)
        {
            try
            {
                if (OpsContext.CheckIsOpen && _stateService.HasEventState())
                {
                    OrderEventCourseItems();
                    return;
                }

                ParseContentKeys(contentKeys, out var menusKey, out var eventsKey);
                Logger?.LogAlways($"[RunPartyExt] Loading EMC content '{menusKey}' and '{eventsKey}' (RVC {OpsContext.RvcNumber}).");

                var menusFile = _contentRepository.LoadMenusFile(menusKey);
                if (menusFile == null || menusFile.Menus == null || menusFile.Menus.Count == 0)
                {
                    OpsContext.ShowMessage($"Nessun menu trovato nel contenuto EMC '{menusKey}'.");
                    return;
                }

                var eventsFile = _contentRepository.LoadEventsFile(eventsKey);
                if (eventsFile == null || eventsFile.Events == null || eventsFile.Events.Count == 0)
                {
                    OpsContext.ShowMessage($"Nessun evento trovato nel contenuto EMC '{eventsKey}'.");
                    return;
                }

                var menusByNumber = menusFile.Menus
                    .Where(m => m != null)
                    .GroupBy(m => m.MenuNumber)
                    .ToDictionary(g => g.Key, g => g.First());

                var sortedEvents = eventsFile.Events
                    .Where(e => e != null)
                    .OrderBy(e => e.EventDate)
                    .ThenBy(e => e.Description)
                    .ToList();

                var selectionEntries = BuildEventSelectionEntries(sortedEvents, menusByNumber);
                var selectedIndex = OpsContext.SelectionRequest(
                    "Seleziona Evento RunParty",
                    "Scegli l'evento da aprire sul conto:",
                    selectionEntries);

                if (!selectedIndex.HasValue || selectedIndex.Value < 0 || selectedIndex.Value >= sortedEvents.Count)
                {
                    return;
                }

                var selectedEvent = sortedEvents[selectedIndex.Value];
                if (!menusByNumber.TryGetValue(selectedEvent.MenuNumber, out var menuDef))
                {
                    OpsContext.ShowError(
                        $"Menu #{selectedEvent.MenuNumber} associato all'evento '{selectedEvent.Description}' non trovato in '{menusKey}'.");
                    return;
                }

                if (!ConfirmOpenEvent(selectedEvent, menuDef))
                {
                    return;
                }

                var result = _posCheckService.OpenCheckAndInitializeEvent(selectedEvent, menuDef);
                if (!result.Success)
                {
                    OpsContext.ShowError(result.Message);
                    return;
                }

                OpsContext.ShowMessage(result.Message);
            }
            catch (Exception ex)
            {
                Logger?.LogAlways($"[RunPartyExt] OpenPartyEvent error: {ex}");
                OpsContext.ShowError($"Errore RunParty: {ex.Message}");
            }
        }

        /// <summary>
        /// EMC button entry point to select a course and ring up remaining sold items
        /// tracked inside the open check's Extension Data.
        /// </summary>
        [ExtensibilityMethod]
        public void OrderEventCourseItems()
        {
            try
            {
                if (!OpsContext.CheckIsOpen)
                {
                    OpsContext.ShowMessage("Apri prima un conto associato ad un evento RunParty.");
                    return;
                }

                var state = _stateService.TryLoadState();
                if (state == null)
                {
                    OpsContext.ShowMessage("Il conto corrente non contiene dati evento RunParty (Check Extension Data).");
                    return;
                }

                var hasKitchenCourses = state.KitchenCourses != null && state.KitchenCourses.Count > 0;
                var hasBevande = state.Bevande != null && state.Bevande.Count > 0;
                if (!hasKitchenCourses && !hasBevande)
                {
                    OpsContext.ShowMessage($"L'evento '{state.Description}' non ha portate o bevande configurate.");
                    return;
                }

                var itemNames = _contentRepository.LoadMenuItemNamesLookup();

                while (true)
                {
                    var kitchenList = state.KitchenCourses ?? new List<CheckCourseState>();
                    var courseEntries = BuildCourseSelectionEntries(kitchenList);

                    var bevandeIndex = -1;
                    if (hasBevande)
                    {
                        bevandeIndex = courseEntries.Count;
                        var bevSold = state.Bevande.Sum(i => Math.Max(0, i.SoldQuantity));
                        var bevRem = state.Bevande.Sum(i => i.RemainingQuantity);
                        courseEntries.Add(new OpsSelectionEntry(
                            courseEntries.Count + 1,
                            $"Bevande — Residui: {bevRem}/{bevSold}",
                            courseEntries.Count + 1,
                            state.Bevande));
                    }

                    var summaryIndex = courseEntries.Count;
                    courseEntries.Add(new OpsSelectionEntry(
                        courseEntries.Count + 1,
                        "[Riepilogo Evento & Note]",
                        courseEntries.Count + 1,
                        null));

                    var courseIndex = OpsContext.SelectionRequest(
                        $"RunParty — {state.Description}",
                        "Seleziona portata o bevande da battere (Annulla per uscire):",
                        courseEntries);

                    if (!courseIndex.HasValue || courseIndex.Value < 0 || courseIndex.Value >= courseEntries.Count)
                    {
                        break;
                    }

                    if (courseIndex.Value == summaryIndex)
                    {
                        ShowStateSummaryDialog(state, itemNames);
                        continue;
                    }

                    if (courseIndex.Value == bevandeIndex)
                    {
                        RunItemsSelectionLoop(state, "Bevande", state.Bevande, itemNames);
                        continue;
                    }

                    var selectedCourse = kitchenList[courseIndex.Value];
                    RunItemsSelectionLoop(state, selectedCourse.CourseName, selectedCourse.Items, itemNames);
                }
            }
            catch (Exception ex)
            {
                Logger?.LogAlways($"[RunPartyExt] OrderEventCourseItems error: {ex}");
                OpsContext.ShowError($"Errore gestione portate RunParty: {ex.Message}");
            }
        }

        /// <summary>
        /// EMC button entry point showing a read-only summary of the event, notes,
        /// and remaining quantities stored in the open check's Extension Data.
        /// </summary>
        [ExtensibilityMethod]
        public void ShowEventSummary()
        {
            try
            {
                if (!OpsContext.CheckIsOpen)
                {
                    OpsContext.ShowMessage("Nessun conto aperto.");
                    return;
                }

                var state = _stateService.TryLoadState();
                if (state == null)
                {
                    OpsContext.ShowMessage("Il conto corrente non ha un evento RunParty associato.");
                    return;
                }

                var itemNames = _contentRepository.LoadMenuItemNamesLookup();
                ShowStateSummaryDialog(state, itemNames);
            }
            catch (Exception ex)
            {
                Logger?.LogAlways($"[RunPartyExt] ShowEventSummary error: {ex}");
                OpsContext.ShowError($"Errore riepilogo RunParty: {ex.Message}");
            }
        }

        private void RunItemsSelectionLoop(
            CheckEventState state,
            string sectionTitle,
            List<CheckCourseItemState> items,
            Dictionary<long, string> itemNames)
        {
            if (items == null || items.Count == 0)
            {
                OpsContext.ShowMessage($"Nessun articolo venduto previsto per '{sectionTitle}'.");
                return;
            }

            while (true)
            {
                var itemEntries = new List<OpsSelectionEntry>(items.Count);
                for (var i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    var name = ResolveItemName(item.ItemCode, itemNames);
                    var label = $"{name} [{item.ItemCode}] — Residui: {item.RemainingQuantity}/{item.SoldQuantity}";
                    itemEntries.Add(new OpsSelectionEntry(i + 1, label, i + 1, item));
                }

                var itemIndex = OpsContext.SelectionRequest(
                    $"Sezione: {sectionTitle}",
                    "Seleziona l'articolo da inserire sul conto (Annulla per tornare indietro):",
                    itemEntries);

                if (!itemIndex.HasValue || itemIndex.Value < 0 || itemIndex.Value >= items.Count)
                {
                    break;
                }

                var selectedItem = items[itemIndex.Value];
                var itemName = ResolveItemName(selectedItem.ItemCode, itemNames);
                var defaultQty = selectedItem.RemainingQuantity > 0 ? selectedItem.RemainingQuantity : 1;

                var requestedQty = OpsContext.RequestNumericEntry(
                    $"{itemName} (Residui: {selectedItem.RemainingQuantity}/{selectedItem.SoldQuantity})",
                    "Quantità da inserire sul conto:",
                    defaultQty);

                if (!requestedQty.HasValue || requestedQty.Value <= 0)
                {
                    continue;
                }

                var qty = (int)requestedQty.Value;
                if (qty > selectedItem.RemainingQuantity)
                {
                    var proceedOver = OpsContext.AskQuestion(
                        $"Attenzione: stai inserendo {qty} pz di '{itemName}', ma ne risultano residui solo {selectedItem.RemainingQuantity}.\nContinuare comunque?");
                    if (!proceedOver)
                    {
                        continue;
                    }
                }

                var posted = _posCheckService.PostMenuItem(selectedItem.ItemCode, itemName, qty, out var err);
                if (posted > 0)
                {
                    selectedItem.OrderedQuantity += posted;
                    _stateService.SaveState(state);
                }

                if (!string.IsNullOrEmpty(err))
                {
                    OpsContext.ShowError(err);
                }
            }
        }

        private void ShowStateSummaryDialog(CheckEventState state, Dictionary<long, string> itemNames)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Evento: {state.Description} ({state.EventDate})");
            if (state.Tavolo > 0)
            {
                sb.AppendLine($"Tavolo: {state.Tavolo}");
            }

            sb.AppendLine($"Menu #{state.MenuNumber}: {state.MenuName} — {state.ParticipantsCount} pax");

            if (!string.IsNullOrWhiteSpace(state.Notes))
            {
                sb.AppendLine($"Note: {state.Notes}");
            }

            sb.AppendLine();
            if (state.KitchenCourses != null)
            {
                foreach (var course in state.KitchenCourses)
                {
                    var rem = course.Items.Sum(i => i.RemainingQuantity);
                    var sold = course.Items.Sum(i => i.SoldQuantity);
                    sb.AppendLine($"[{course.CourseName}] Residui {rem}/{sold}:");

                    foreach (var item in course.Items)
                    {
                        var name = ResolveItemName(item.ItemCode, itemNames);
                        sb.AppendLine($"  • {name} [{item.ItemCode}]: {item.RemainingQuantity} res. (ord. {item.OrderedQuantity}/{item.SoldQuantity})");
                    }
                }
            }

            if (state.Bevande != null && state.Bevande.Count > 0)
            {
                var bevRem = state.Bevande.Sum(i => i.RemainingQuantity);
                var bevSold = state.Bevande.Sum(i => i.SoldQuantity);
                sb.AppendLine($"[Bevande] Residui {bevRem}/{bevSold}:");

                foreach (var item in state.Bevande)
                {
                    var name = ResolveItemName(item.ItemCode, itemNames);
                    sb.AppendLine($"  • {name} [{item.ItemCode}]: {item.RemainingQuantity} res. (ord. {item.OrderedQuantity}/{item.SoldQuantity})");
                }
            }

            OpsContext.ShowMessage(sb.ToString());
        }

        private static List<OpsSelectionEntry> BuildEventSelectionEntries(
            IReadOnlyList<PartyEvent> events,
            Dictionary<int, PartyMenuDefinition> menusByNumber)
        {
            var entries = new List<OpsSelectionEntry>(events.Count);
            for (var i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                var menuName = menusByNumber.TryGetValue(ev.MenuNumber, out var menu)
                    ? menu.Name
                    : $"Menu #{ev.MenuNumber}";

                var label = $"{ev.EventDate:dd/MM} | {ev.Description} | {menuName} ({ev.ParticipantsCount} pax)";
                entries.Add(new OpsSelectionEntry(i + 1, label, i + 1, ev));
            }

            return entries;
        }

        private static List<OpsSelectionEntry> BuildCourseSelectionEntries(IReadOnlyList<CheckCourseState> courses)
        {
            var entries = new List<OpsSelectionEntry>(courses.Count);
            for (var i = 0; i < courses.Count; i++)
            {
                var c = courses[i];
                var sold = c.Items?.Sum(it => Math.Max(0, it.SoldQuantity)) ?? 0;
                var rem = c.Items?.Sum(it => it.RemainingQuantity) ?? 0;
                var label = $"{c.CourseName} — Residui: {rem}/{sold}";
                entries.Add(new OpsSelectionEntry(i + 1, label, i + 1, c));
            }

            return entries;
        }

        private bool ConfirmOpenEvent(PartyEvent ev, PartyMenuDefinition menuDef)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Evento: {ev.Description}");
            sb.AppendLine($"Data: {ev.EventDate:dd/MM/yyyy}");
            if (ev.Tavolo > 0)
            {
                sb.AppendLine($"Tavolo: {ev.Tavolo}");
            }

            sb.AppendLine($"Menu #{menuDef.MenuNumber}: {menuDef.Name} (Cod. {menuDef.MenuItemCode})");
            sb.AppendLine($"Partecipanti: {ev.ParticipantsCount}");

            if (!string.IsNullOrWhiteSpace(ev.Notes))
            {
                sb.AppendLine($"Note: {ev.Notes}");
            }

            sb.AppendLine();
            sb.Append(OpsContext.CheckIsOpen
                ? $"Aggiungere al conto aperto (#{OpsContext.CheckNumber})?"
                : "Aprire il conto, battere il menu e salvare le portate nei dati Extension?");

            return OpsContext.AskQuestion(sb.ToString());
        }

        private static string ResolveItemName(long itemCode, Dictionary<long, string> lookup)
        {
            return lookup != null && lookup.TryGetValue(itemCode, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name
                : $"Articolo #{itemCode}";
        }

        private static void ParseContentKeys(string rawArg, out string menusKey, out string eventsKey)
        {
            menusKey = PartyMenusFile.DefaultEmcContentKey;
            eventsKey = PartyEventsFile.DefaultEmcContentKey;

            if (string.IsNullOrWhiteSpace(rawArg))
            {
                return;
            }

            var parts = rawArg.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 1 && !string.IsNullOrWhiteSpace(parts[0]))
            {
                menusKey = parts[0].Trim();
            }

            if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]))
            {
                eventsKey = parts[1].Trim();
            }
        }
    }
}
