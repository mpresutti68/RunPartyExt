using System;
using System.Collections.Generic;
using Micros.Ops;
using Micros.Ops.Extensibility;
using RunParty.Contracts;

namespace RunPartyExt.Services
{
    internal sealed class PosCheckExecutionResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int PostedItemsCount { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Handles Simphony POS check opening, menu item posting, and Check Extension Data initialization.
    /// </summary>
    internal sealed class PosCheckService
    {
        private readonly OpsExtensibilityApplication _app;
        private readonly CheckExtensionStateService _stateService;

        public PosCheckService(
            OpsExtensibilityApplication app,
            CheckExtensionStateService stateService)
        {
            _app = app ?? throw new ArgumentNullException(nameof(app));
            _stateService = stateService ?? throw new ArgumentNullException(nameof(stateService));
        }

        /// <summary>
        /// Opens a check (if none is open), sets guest count = participants, rings up the menu item
        /// (menuDef.MenuItemCode x ParticipantsCount), and stores per-course quantities in Check Extension Data.
        /// </summary>
        public PosCheckExecutionResult OpenCheckAndInitializeEvent(
            PartyEvent partyEvent,
            PartyMenuDefinition menuDef)
        {
            var result = new PosCheckExecutionResult();
            var ops = _app.OpsContext;

            if (!ops.CheckIsOpen)
            {
                var openResult = OpenCheckForEvent(partyEvent);
                if (openResult != CommandResult.Success || !ops.CheckIsOpen)
                {
                    result.Success = false;
                    result.Message = $"Impossibile aprire il conto per l'evento '{partyEvent.Description}' (esito: {openResult?.ToLogString() ?? "null"}).";
                    return result;
                }

                if (partyEvent.ParticipantsCount > 0)
                {
                    var guestCmd = new OpsCommand(OpsCommandType.GuestCount)
                    {
                        Number = partyEvent.ParticipantsCount
                    };
                    var guestResult = ops.ProcessCommand(guestCmd);
                    if (guestResult != CommandResult.Success)
                    {
                        result.Warnings.Add($"Numero ospiti ({partyEvent.ParticipantsCount}) non impostato: {guestResult?.ToLogString()}");
                    }
                }
            }

            // Ring up the Menu item itself (menuItemCode x participantsCount)
            var menuQty = Math.Max(1, partyEvent.ParticipantsCount);
            if (menuDef.MenuItemCode > 0)
            {
                var posted = PostMenuItem(menuDef.MenuItemCode, menuDef.Name, menuQty, out var err);
                result.PostedItemsCount += posted;
                if (!string.IsNullOrEmpty(err))
                {
                    result.Warnings.Add(err);
                }
            }
            else
            {
                result.Warnings.Add($"Il Menu #{menuDef.MenuNumber} non ha un MenuItemCode configurato.");
            }

            // Save sold course quantities into Check Extension Data so operators can track & ring up courses
            var initialState = BuildInitialCheckState(partyEvent, menuDef);
            if (!_stateService.SaveState(initialState))
            {
                result.Warnings.Add("Impossibile salvare lo stato evento nei Check Extension Data.");
            }

            result.Success = true;
            var baseMsg = $"Evento '{partyEvent.Description}' aperto sul conto #{ops.CheckNumber} ({result.PostedItemsCount}x {menuDef.Name}).";
            if (!string.IsNullOrWhiteSpace(partyEvent.Notes))
            {
                baseMsg += $"\nNote: {partyEvent.Notes}";
            }

            result.Message = result.Warnings.Count == 0
                ? baseMsg
                : baseMsg + "\n\nAvvisi:\n- " + string.Join("\n- ", result.Warnings);

            return result;
        }

        /// <summary>
        /// Rings up a single course dish on the open check for the requested quantity.
        /// Returns the number of pieces successfully posted.
        /// </summary>
        public int PostMenuItem(long objectNumber, string displayName, int quantity, out string errorDetail)
        {
            errorDetail = null;
            var posted = 0;

            for (var i = 0; i < quantity; i++)
            {
                var miCmd = new OpsCommand(OpsCommandType.MenuItem)
                {
                    Number = objectNumber
                };

                var cmdResult = _app.OpsContext.ProcessCommand(miCmd);
                if (cmdResult != CommandResult.Success)
                {
                    errorDetail = $"Articolo #{objectNumber} ({displayName}) interrotto a {posted}/{quantity}: {cmdResult?.ToLogString()}";
                    _app.Logger?.LogAlways($"[RunPartyExt] {errorDetail}");
                    break;
                }

                posted++;
            }

            return posted;
        }

        private CommandResult OpenCheckForEvent(PartyEvent partyEvent)
        {
            var ops = _app.OpsContext;

            if (partyEvent.Tavolo > 0)
            {
                var byTableCmd = new OpsCommand(OpsCommandType.BeginCheckByTable)
                {
                    Number = partyEvent.Tavolo
                };

                var byTableResult = ops.ProcessCommand(byTableCmd);
                if (byTableResult == CommandResult.Success && ops.CheckIsOpen)
                {
                    return byTableResult;
                }

                return byTableResult;
            }

            var checkLabel = BuildCheckName(partyEvent);

            if (!string.IsNullOrWhiteSpace(checkLabel))
            {
                var byNameCmd = new OpsCommand(OpsCommandType.BeginCheckByName)
                {
                    Text = checkLabel
                };

                var byNameResult = ops.ProcessCommand(byNameCmd);
                if (byNameResult == CommandResult.Success && ops.CheckIsOpen)
                {
                    return byNameResult;
                }
            }

            return ops.ProcessCommand(new OpsCommand(OpsCommandType.BeginCheck));
        }

        private static CheckEventState BuildInitialCheckState(PartyEvent partyEvent, PartyMenuDefinition menuDef)
        {
            var state = new CheckEventState
            {
                EventDate = partyEvent.EventDate.ToString("yyyy-MM-dd"),
                Description = partyEvent.Description ?? string.Empty,
                Tavolo = partyEvent.Tavolo,
                MenuNumber = menuDef.MenuNumber,
                MenuName = menuDef.Name ?? string.Empty,
                MenuItemCode = menuDef.MenuItemCode,
                ParticipantsCount = partyEvent.ParticipantsCount,
                Notes = partyEvent.Notes ?? string.Empty
            };

            if (partyEvent.KitchenCourses != null)
            {
                foreach (var course in partyEvent.KitchenCourses)
                {
                    if (course == null)
                    {
                        continue;
                    }

                    var cState = new CheckCourseState
                    {
                        CourseName = course.CourseName ?? string.Empty
                    };

                    if (course.Items != null)
                    {
                        foreach (var item in course.Items)
                        {
                            if (item == null || item.ItemCode <= 0 || item.Quantity <= 0)
                            {
                                continue;
                            }

                            cState.Items.Add(new CheckCourseItemState
                            {
                                ItemCode = item.ItemCode,
                                SoldQuantity = item.Quantity,
                                OrderedQuantity = 0
                            });
                        }
                    }

                    state.KitchenCourses.Add(cState);
                }
            }

            if (partyEvent.Bevande != null)
            {
                foreach (var bev in partyEvent.Bevande)
                {
                    if (bev == null || bev.ItemCode <= 0 || bev.Quantity <= 0)
                    {
                        continue;
                    }

                    state.Bevande.Add(new CheckCourseItemState
                    {
                        ItemCode = bev.ItemCode,
                        SoldQuantity = bev.Quantity,
                        OrderedQuantity = 0
                    });
                }
            }

            return state;
        }

        private static string BuildCheckName(PartyEvent partyEvent)
        {
            var candidate = partyEvent.Description?.Trim();
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return $"EVT {partyEvent.EventDate:dd/MM}";
            }

            return candidate.Length <= 24 ? candidate : candidate.Substring(0, 24).Trim();
        }
    }
}
