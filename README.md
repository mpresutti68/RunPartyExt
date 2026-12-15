# RunPartyExt

Extension Application C# cross-platform (**Windows & Android**) per **Oracle MICROS Simphony 19.8.1+ / 19.9.4**.

Permette agli operatori POS di aprire conti legati ad eventi/feste configurati tramite `RunPartyBO`, battere il menu per il numero di partecipanti e gestire le portate cucina e le bevande con tracciamento automatico delle quantità residue nei **Check Extension Data**.

## Funzionalità sul POS

1. **Apertura evento (`OpenPartyEvent`)**:
   - Legge i 2 file JSON caricati manualmente su EMC: **`RunPartyMenus`** e **`RunPartyEvents`**.
   - Mostra all'operatore l'elenco eventi tramite `OpsContext.SelectionRequest` (compatibile con Windows e Android).
   - Apre il conto (per tavolo se `tavolo > 0`, altrimenti per nome/standard), imposta i coperti = `participantsCount`, batte `menuItemCode × participantsCount` e salva le quantità per portate cucina e bevande nei **Check Extension Data** (`OpsContext.Check.ExtensibilityDetail`).
   - *(Comodità: premendo `OpenPartyEvent` su un conto che ha già un evento RunParty collegato, si entra direttamente nella gestione portate e bevande.)*
2. **Inserimento portate & bevande (`OrderEventCourseItems`)**:
   - Legge lo stato salvato nei **Check Extension Data** del conto aperto e risolve i nomi degli articoli dal `DataStore` Simphony a partire dal solo `itemCode`.
   - Mostra portate cucina, sezione **Bevande** e quantità residue (`Residui: X/Y`), chiede la quantità da battere (con avviso se supera il residuo), inserisce l'articolo sul conto e aggiorna automaticamente le quantità residue nei Check Extension Data.
3. **Riepilogo evento (`ShowEventSummary`)**:
   - Mostra riepilogo evento, tavolo, note e residui di tutte le portate e bevande salvati sul conto.

## Struttura del repository

```text
RunPartyExt/
├── RunPartyExt.sln
├── samples/
│   ├── RunPartyMenus.json      # Esempio file JSON #1 (EMC Key: RunPartyMenus)
│   └── RunPartyEvents.json     # Esempio file JSON #2 (EMC Key: RunPartyEvents)
└── src/
    └── RunPartyExt/
        ├── RunPartyExt.csproj
        ├── RunPartyExtensionFactory.cs
        ├── RunPartyExtensionApplication.cs
        ├── Contracts/          # Contratti JSON condivisi (allineati a RunPartyBO)
        └── Services/
            ├── EventContentRepository.cs
            ├── CheckExtensionStateService.cs
            └── PosCheckService.cs
```

## Prerequisiti di Build

- **.NET SDK** (con targeting pack per `.NET Framework 4.7.2` / `net472`).
- Librerie runtime di **Oracle MICROS Simphony** (non incluse nel repository):
  - `Ops.dll`
  - `PosCore.dll`
  - `PosCommonClasses.dll`
  - `Newtonsoft.Json.dll`

Di default il progetto cerca le DLL in:

```text
C:\Micros\Simphony\WebServer\wwwroot\EGateway\Handlers
```

Se le DLL si trovano in un percorso diverso, passa la proprietà MSBuild `SimphonyDllPath`.

## Build

```powershell
# Build con percorso predefinito delle DLL Simphony
dotnet build RunPartyExt.sln -c Release

# Oppure specificando un percorso personalizzato per le DLL Simphony
dotnet build RunPartyExt.sln -c Release -p:SimphonyDllPath="C:\percorso\alle\dll\Simphony"
```

La build produce un'unica DLL (`src\RunPartyExt\bin\Release\net472\RunPartyExt.dll`) pronta per il caricamento in EMC: i contratti dati sono compilati direttamente nell'assembly e le librerie Simphony sono referenziate con `Private=False`.

## Configurazione in Simphony EMC

1. Crea una nuova **Extension Application** (es. `RunPartyExt`) e nella tab **Content** carica `RunPartyExt.dll` (tipo *DLL*, *Disk File Name* `RunPartyExt.dll`).
2. In **EMC → Setup → Visual → Content** (Content globale), carica i 2 file JSON esportati da `RunPartyBO`:
   - **File #1** con nome **`RunPartyMenus`** (tipo *Text / JSON*) — vedi `samples/RunPartyMenus.json`.
   - **File #2** con nome **`RunPartyEvents`** (tipo *Text / JSON*) — vedi `samples/RunPartyEvents.json`.
3. In **Page Design**, aggiungi i pulsanti *Function → Extensibility → Run Extensibility App*:
   - `OpenPartyEvent` *(0 parametri, usa le chiavi predefinite `RunPartyMenus` e `RunPartyEvents`)*
   - `OpenPartyEventWithKeys` *(opzionale, accetta l'argomento `ChiaveMenu;ChiaveEventi` per chiavi EMC personalizzate)*
   - `OrderEventCourseItems` *(opzionale, pulsante dedicato alla gestione portate e bevande)*
   - `ShowEventSummary` *(opzionale, per consultare note e residui)*
