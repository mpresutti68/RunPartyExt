# RunPartyExt — Antigravity Project Instructions

Rispondi sempre all'utente in **italiano** (conciso e pratico).

## Panoramica del progetto

- **RunPartyExt** è una Extension Application C# (`.NET Framework 4.7.2` / `net472`) cross-platform (**Windows & Android**) per **Oracle MICROS Simphony 19.8.1+ / 19.9.4**.
- Repository GitHub autonomo: `https://github.com/mpresutti68/RunPartyExt` (branch principale: `main`).
- Funzionalità sul POS:
  1. `OpenPartyEvent()` — legge i JSON `RunPartyMenus` e `RunPartyEvents` dal **Content globale EMC**, fa scegliere l'evento, apre il conto (per tavolo se `Tavolo > 0`, altrimenti per nome/standard), imposta i coperti (`ParticipantsCount`), batte `MenuItemCode × ParticipantsCount` e salva portate cucina + bevande nei **Check Extension Data** (`RunPartyEventState`). Se il conto aperto ha già uno stato RunParty, entra direttamente in `OrderEventCourseItems()`.
  2. `OpenPartyEventWithKeys(object contentKeys)` — variante opzionale che accetta `"MenusKey;EventsKey"`.
  3. `OrderEventCourseItems()` — legge lo stato dai Check Extension Data, risolve i nomi degli articoli dal `DataStore` (`ReadAllMenuItemMasters`), fa scegliere portata/bevande e quantità, avvisa se supera il residuo, batte l'articolo e aggiorna le quantità residue.
  4. `ShowEventSummary()` — riepilogo in sola lettura di evento, tavolo, note e residui.

## Struttura del codice

- `RunPartyExt.sln`
- `src/RunPartyExt/RunPartyExt.csproj` — progetto SDK-style (`net472`), single-DLL deployment.
- `src/RunPartyExt/version.txt` — versione corrente (`major.minor.build.revision`), incrementata automaticamente ad ogni build.
- `src/RunPartyExt/Properties/launchSettings.json` — profilo debug Visual Studio `Simphony ServiceHost` (`C:\Micros\Simphony\WebServer\ServiceHost.exe`).
- `src/RunPartyExt/RunPartyExtensionFactory.cs` — `IExtensibilityAssemblyFactory`.
- `src/RunPartyExt/RunPartyExtensionApplication.cs` — entry point `[ExtensibilityMethod]` e flussi UI POS.
- `src/RunPartyExt/Services/EventContentRepository.cs` — lettura JSON da EMC Content globale + lookup nomi articoli da `DataStore`.
- `src/RunPartyExt/Services/CheckExtensionStateService.cs` — persistenza `CheckEventState` in `OpsContext.Check.ExtensibilityDetail`.
- `src/RunPartyExt/Services/PosCheckService.cs` — apertura conto, coperti e battuta articoli via `OpsCommand`.
- `src/RunPartyExt/Contracts/` — modelli JSON (`PartyMenusFile.cs`, `PartyEventsFile.cs`, `PartyEvent.cs`, `CheckEventState.cs`). Sono copiati localmente per rendere il repo autonomo, ma devono rimanere allineati allo schema esportato da `RunPartyBO`.
- `samples/` — file JSON di esempio (`RunPartyMenus.json`, `RunPartyEvents.json`).

## Regole tecniche Simphony (verificate sul POS)

1. **Firme `[ExtensibilityMethod]`**:
   - `ExecutionEnvironment.ExamineApplication` accetta **solo 0 parametri `()` oppure 1 parametro `object`** — **mai `string`**!
   - Quando in EMC Page Design il campo *Arguments* è vuoto, Simphony cerca un metodo a **0 parametri** (`OpenPartyEvent()`).
   - Non usare overload con lo stesso nome su `[ExtensibilityMethod]`: usa nomi distinti (`OpenPartyEvent()` vs `OpenPartyEventWithKeys(object)`).
2. **Lettura JSON solo da Content globale EMC**:
   - `RunPartyMenus` e `RunPartyEvents` sono caricati in **EMC → Setup → Visual → Content** (Content globale), **non** in Extension Application Content.
   - `EventContentRepository` legge esclusivamente da `DataStore.ReadContentByName(rvcId, key)` con fallback case-insensitive su `DataStore.ReadAllContent(rvcId)` e `DataStore.ReadContentDataByID(...)`.
3. **Decodifica `DataBlob` in UTF-16 LE**:
   - Simphony EMC salva i contenuti testuali in `DbContentData.DataBlob` come **UTF-16 Little-Endian senza BOM** (`Encoding.Unicode`).
   - Mantenere sempre `DecodeContentBytes` (gestisce BOM + euristica UTF-16 LE/BE + fallback UTF-8 e rimuove `\uFEFF` e `\0`), così caratteri accentati (es. `Menù`) e JSON vengono decodificati correttamente.
4. **Compatibilità Windows & Android**:
   - Usare esclusivamente dialog native `OpsContext` (`SelectionRequest`, `RequestNumericEntry`, `AskQuestion`, `ShowMessage`, `ShowError`). Nessuna dipendenza WinForms/WPF.
5. **Single-DLL deployment**:
   - Tutte le reference Simphony (`Ops.dll`, `PosCore.dll`, `PosCommonClasses.dll`, `Newtonsoft.Json.dll`) puntano a `$(SimphonyDllPath)` (`C:\Micros\Simphony\WebServer\wwwroot\EGateway\Handlers`) con `<Private>False</Private>`.
   - Non committare mai DLL proprietarie di Simphony.

## Build, versioning, deploy e debug

- **Auto-incremento versione**: il target MSBuild `AutoIncrementVersion` (con `Condition="'$(DesignTimeBuild)' != 'true' And '$(BuildingProject)' != 'false'"`) legge `src/RunPartyExt/version.txt`, incrementa di `+1` l'ultimo valore (`revision`) e aggiorna `FileVersion`, `AssemblyVersion` e `Version`.
- **Post-build deploy**: il target `PostBuild` copia `RunPartyExt.dll` in `$(SimphonyDeployPath)` (`C:\Micros\Simphony\WebServer\wwwroot\EGateway\Handlers\ExtensionApplications\RunParty\RunPartyExt.dll`) rimuovendo prima `ReadOnly` (`attrib -R`), copiando con `copy /Y` e reimpostando `ReadOnly` (`attrib +R`).
- **Blocco file durante debug**: se `ServiceHost.exe` è in esecuzione tiene bloccata `RunPartyExt.dll` nella cartella di deploy; chiudere il debug prima di ricompilare.
- **Comandi build**:
  - `dotnet build RunPartyExt.sln -c Debug`
  - `dotnet build RunPartyExt.sln -c Release`

## Funzionalità non ancora implementate (stato noto)

- Filtro eventi per data o marcatura eventi già aperti in `OpenPartyEvent`.
- Intercettazione di void/storni sul conto per riallineare automaticamente le quantità residue in `CheckEventState`.
- Flusso per modificare evento o numero partecipanti dopo l'apertura del conto.
