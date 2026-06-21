# TheVault API Documentation

## Überblick

Neben der bestehenden CLI gibt es jetzt ein zweites Projekt:

- `TheVault`: Console-App / CLI
- `TheVault.Api`: .NET-10-Klassenbibliothek als typisierte Schnittstelle für spätere GUI-Clients

Die Library nimmt dir das Zusammenbauen von CLI-Kommandos ab. Du arbeitest stattdessen mit normalen C#-Typen wie `VaultConnectionOptions`, `VaultClient`, `VaultToolkit` und den bestehenden Modelltypen aus `TheVault.Models`.

## Projekte

- API-Projekt: [TheVault.Api.csproj](/E:/SMTP_TESTER/TheVault/TheVault.Api/TheVault.Api.csproj)
- Vault-Client: [VaultClient.cs](/E:/SMTP_TESTER/TheVault/TheVault.Api/VaultClient.cs)
- Setup-/Key-API: [VaultToolkit.cs](/E:/SMTP_TESTER/TheVault/TheVault.Api/VaultToolkit.cs)

## Einstieg

```csharp
using TheVault.Api;

IVaultToolkit toolkit = new VaultToolkit();

var init = toolkit.InitializeVault(new InitializeVaultRequest(
    VaultPath: @"C:\Vault",
    VaultPassword: "secret"));

IVaultClient client = toolkit.CreateClient(new VaultConnectionOptions(
    VaultPath: @"C:\Vault",
    VaultPassword: "secret"));

VaultOverview overview = client.GetOverview();
VaultDirectoryView root = client.BrowseDirectory("/root");
client.WriteText("/root/readme.txt", "Hallo Vault");
VaultFileContent file = client.ReadFileContent("/root/readme.txt");
```

## Haupttypen

### Verbindung

- `VaultConnectionOptions`
  - `VaultPath`
  - `VaultPassword`
  - `KeyPath` optional
  - `KeyPassword` optional

### Setup / Schlüssel

- `VaultToolkit`
  - `CreateClient(...)`
  - `InitializeVault(...)`
  - `GenerateKey(...)`
  - `ProtectKey(...)`
  - `ExportPublicKey(...)`

### Vault-Arbeit

- `VaultClient`
  - Überblick / Session
  - Dateisystem lesen
  - Dateien / Ordner ändern
  - Rechte vergeben
  - Benutzer anzeigen

## Feature-Mapping

| CLI | API |
| --- | --- |
| `init` | `VaultToolkit.InitializeVault` |
| `info` | `VaultClient.GetOverview` |
| `mkdir` | `VaultClient.CreateDirectory` |
| `import` | `VaultClient.Import` |
| `write --text` | `VaultClient.WriteText` |
| `write --src` | `VaultClient.WriteFromFile` |
| kein direktes CLI-Pendant | `VaultClient.WriteBytes` |
| `cat` | `VaultClient.ReadFileContent`, `VaultClient.ReadFileBytes` |
| `export` | `VaultClient.ExportFile` |
| `copy` | `VaultClient.Copy` |
| `move` | `VaultClient.Move` |
| `delete` | `VaultClient.Delete` |
| `ls` | `VaultClient.BrowseDirectory` |
| `tree` | `VaultClient.GetTree` |
| `grant` | `VaultClient.Grant` |
| `users` | `VaultClient.GetUsers` |
| `protect-key` | `VaultToolkit.ProtectKey` |
| `keygen` | `VaultToolkit.GenerateKey` |
| `public-key` | `VaultToolkit.ExportPublicKey` |
| `verify` / `verify --repair` | `VaultClient.Verify` / `VaultToolkit.RepairVault` |
| `set-name` | `VaultToolkit.SetVaultName` |
| `change-password` | `VaultToolkit.ChangeVaultPassword` |
| `change-key-password` | `VaultToolkit.ChangeKeyPassword` |
| REPL / `shell` | durch direkte Methodenaufrufe des `VaultClient` ersetzt |

## Wichtige Methoden

### VaultToolkit

- `InitializeVault(InitializeVaultRequest request)`
  - erstellt einen neuen Vault
  - Rückgabe: `VaultInitializationResult`

- `GenerateKey(KeyGenerationRequest request)`
  - erstellt einen verschlüsselten privaten Schlüsselcontainer
  - Rückgabe: `KeyGenerationResult`

- `ProtectKey(ProtectKeyRequest request)`
  - verpackt einen vorhandenen privaten PEM-Schlüssel in den TheVault-Keycontainer
  - Rückgabe: `ProtectedKeyResult`

- `ExportPublicKey(PublicKeyExportRequest request)`
  - exportiert den öffentlichen Schlüssel aus einer Key-Datei
  - Rückgabe: `PublicKeyExportResult`

- `RepairVault(VaultConnectionOptions connection)`
  - baut das Freshness-Manifest aus dem aktuellen On-Disk-Zustand neu auf (Wiederherstellung nach Crash). Re-segnet, was auf der Platte liegt — **nicht** bei Manipulationsverdacht verwenden.

- `SetVaultName(VaultConnectionOptions connection, string? newName)`
  - setzt (oder löscht bei `null`) den Vault-Namen in der MAC-geschützten `vault.json`. Erfordert das Vault-Passwort (in der Connection).

- `ChangeVaultPassword(VaultConnectionOptions connection, string newVaultPassword)`
  - rotiert das Vault-Passwort: re-verschlüsselt Index, Knoten-Segmente und Journal unter einem aus dem neuen Passwort abgeleiteten Key und stempelt die Metadaten neu. Die `VaultPassword` der Connection ist das aktuelle (alte) Passwort.
  - **Achtung:** schreibt mehrere Dateien nicht-atomar; ein Abbruch mittendrin kann einen Mixed-Key-Zustand hinterlassen, der unter keinem Passwort mehr öffnet.

- `ChangeKeyPassword(string keyPath, string oldKeyPassword, string newKeyPassword)`
  - verpackt die private Key-Datei mit einem neuen Passwort neu (unabhängig von einem Vault).

### VaultClient

- `GetOverview()`
  - liefert Vault-Metadaten und Zähler

- `GetSessionInfo()`
  - liefert aktiven Actor, Owner, Key-Pfad

- `GetPreferredStartDirectory()`
  - sinnvoller Startpfad für eine GUI

- `BrowseDirectory(string vpath = "/")`
  - typisierte Verzeichnisansicht mit Berechtigungsflags

- `GetTree(string vpath = "/")`
  - rekursive Baumansicht als `VaultTreeNode`

- `GetNodeDetails(string vpath)`
  - Detailansicht inkl. direkter und vererbter Rechte

- `ReadFileContent(string vpath)`
  - Text-/Preview-Ansicht

- `ReadFileBytes(string vpath)`
  - vollständige entschlüsselte Bytes

- `Import(string sourcePath, string vpath)`
  - importiert Datei oder Ordner
  - Rückgabe: `ImportResult` mit aufgelöstem Zielpfad

- `WriteText`, `WriteBytes`, `WriteFromFile`
  - schreiben/ersetzen Dateien im Vault

- `Copy`, `Move`, `Delete`
  - Standard-Dateisystemoperationen

- `Grant(...)`
  - vergibt Rechte an einen Public-Key

## Rückgabetypen

- `VaultInitializationResult`
- `KeyGenerationResult`
- `ProtectedKeyResult`
- `PublicKeyExportResult`
- `ImportResult`
- `FileExportResult`
- `VaultTreeNode`

Zusätzlich werden vorhandene Domain-Modelle aus `TheVault.Models` direkt verwendet:

- `VaultOverview`
- `VaultSessionInfo`
- `VaultDirectoryView`
- `VaultNodeDetails`
- `VaultFileContent`
- `VaultUserView`

## Hinweis zur internen Implementierung

Die API ruft denselben `VaultService` auf wie die CLI. Für Operationen, die bisher nur auf `Console.WriteLine(...)` geschrieben haben, kapselt `TheVault.Api` diese Ausgaben intern und stellt sie als `Messages` in passenden Result-Typen bereit.

Das bedeutet:

- GUI-Code muss keine CLI-Kommandos bauen
- GUI-Code bekommt keine Konsolenausgaben direkt ins Gesicht
- die API ist aktuell pro Aufruf über eine interne Console-Synchronisierung serialisiert

Wenn du später noch einen Schritt weiter gehen willst, kann man als Nächstes den `VaultService` vollständig von `Console` entkoppeln und auf echte Result-Objekte umbauen. Die neue API-Schicht ist dafür bereits ein guter Zwischenschritt.

## Sicherheit & Robustheit

Die folgenden Eigenschaften wurden im Zuge eines Security-Reviews umgesetzt.

### Schlüsselableitung (KDF)

- Neue Vaults und Key-Container verwenden **Argon2id** (speicherhart, GPU-resistent). Standardparameter: 64 MiB Speicher, 3 Pässe, Parallelität 1. Die Parameter werden in `KdfInfo` mitgespeichert und sind damit reproduzierbar.
- Der PBKDF2-HMAC-SHA256-Zweig bleibt als Fallback erhalten (`KdfInfo.Algorithm`).
- Pro Operation wird der Passwort-KDF **genau einmal** ausgeführt: Aus dem Master-Key werden Index-Schlüssel (direkt) und Metadaten-MAC-Schlüssel (per HKDF) abgeleitet. Der Master-Key wird im `VaultContext` getragen, damit Speichervorgänge ihn wiederverwenden.

### Integrität

- **`vault.json`** trägt einen `MetadataMacBase64` (HMAC-SHA256, Schlüssel aus dem Vault-Passwort via HKDF). Beim Laden mit Passwort wird der MAC geprüft; Manipulation an `OwnerPublicPem`, KDF-Parametern usw. oder ein falsches Passwort werden sofort erkannt.
- **Journal**: Beim Laden des Index werden alle Journal-Signaturen (RSA-PSS) gegen den Public-Key des jeweiligen Actors verifiziert. Eine ungültige oder fehlende Signatur bricht den Ladevorgang ab.

### Robustheit

- **Atomare Writes**: `vault.json`, der Index, Schlüssel und Objekt-Blobs werden in eine temporäre Datei geschrieben und anschließend per atomarem Rename über das Ziel gelegt. Ein Absturz/Stromausfall mitten im Schreiben kann den Vault damit nicht mehr in einen kaputten Zwischenzustand versetzen.
- **Cross-Prozess-Lock**: Zusätzlich zum prozessinternen Reader/Writer-Lock hält der jeweilige Ressourcen-Owner ein OS-Lock auf `<vault>/.lock`. CLI und GUI können denselben Vault damit nicht gleichzeitig beschreiben und korrumpieren.

### Passwort-Eingabe

- Fehlt `--pass`/`--key-pass` und läuft die CLI interaktiv, wird das Passwort **maskiert abgefragt** (statt es in die Shell-History zu schreiben). Bei umgeleitetem stdin (Skript) bleibt das bisherige Verhalten erhalten.

### Härtungs-Serie (0.7.x)

Diese Punkte wurden in einer zweiten, vollständig getesteten Härtungsrunde umgesetzt — **Portabilität bleibt erhalten** (der Vault ist weiterhin ein verschiebbarer Ordner):

- **Crash-sichere Passwort-Rotation:** Vor der Neuverschlüsselung werden die betroffenen Dateien nach `<vault>/.rotatebak` gesichert; bricht die Rotation ab, wird beim nächsten Öffnen automatisch zurückgerollt (Vault öffnet mit altem Passwort). `VaultRotationRecovery`.
- **Portabler Anti-Rollback-Anker:** MAC-geschützter Mini-Anker (`vaultId`/`generation`/`journalHeadHash`) **neben dem privaten Key** (`<keyname>.anchors.json`) erkennt einen Voll-Snapshot-Rollback des Vault-Ordners. Trust-on-first-use, standardmäßig an, best-effort (fehlender Anker → neu vertrauen). Schutz greift, wenn der Key außerhalb des Vaults liegt (externes-Key-Feature). `VaultAnchorStore`.
- **Vertrauliche Metadaten:** Außer den Bootstrap-Feldern (Format/Version/VaultId/IndexFile/KDF/MAC) werden alle Metadaten (Owner-Public-Key, Name, Zähler, Freshness-Manifest, Journal-Anker, …) als AES-GCM-Blob (`encryptedMeta`) unter dem Vault-Key verschlüsselt. `vault.json` leakt diese Felder nicht mehr.
- **Kein Klartext-Key versehentlich:** Unverschlüsselte Raw-PEM-Schlüssel werden standardmäßig abgelehnt; Opt-in via `--allow-unencrypted-key` bzw. `VaultConnectionOptions.AllowUnencryptedKey`.
- **KDF konfigurierbar:** `init --argon-memory <KiB> --argon-iterations <n> --argon-parallelism <n>` (in `vault.json` gespeichert → reproduzierbar/portabel). Zusätzlich eine Warnung, wenn die GCM-Nonce-Grenze (~2³² Schreibvorgänge pro Schlüssel) näher rückt — mit Empfehlung zur Passwort-Rotation.
- **Secret-Hygiene:** die ungenutzte Passwort-Kopie im `VaultContext` wurde entfernt; abgeleitete Schlüssel werden weiterhin nach Gebrauch genullt. (Managed-String-Passwörter lassen sich in .NET nicht vollständig löschen — bekannte Grenze.)
- **Temp-Klartext (GUI):** beim externen Öffnen entstehende entschlüsselte Temp-Dateien liegen in einem nutzer-privaten, ACL-gehärteten Ordner und werden vor dem Löschen mit Zufallsbytes überschrieben.

### Kompression vor Verschlüsselung (Längen-Seitenkanal)

Optional können Dateiinhalte vor der Verschlüsselung mit LZMA2 komprimiert werden. Das spart Platz, aber: **Kompression-vor-Verschlüsselung kann über die Ciphertext-/Blob-Länge Informationen über den Klartext verraten** (Kompressionsrate). Deshalb ist die Kompression **standardmäßig deaktiviert** und wird vaultweit beim Anlegen per Opt-in aktiviert:

```
thevault init --path C:\Vault --pass secret --compress
```

In der GUI gibt es dafür im Startup-Wizard die Checkbox „Compress file contents before encryption". Die Einstellung wird in `vault.json` (`ContentCompression`) gespeichert, ist Teil des integritätsgeschützten Metadaten-MAC und gilt für alle nachfolgenden Schreibvorgänge in diesem Vault.

> Hinweis: Diese Änderungen brechen das Vault-Format bewusst (kein Rückwärtskompatibilitäts-Pfad). Bestehende Alt-Vaults müssen neu angelegt werden.

### Vault-Name (`--name`)

Ein Vault kann beim Anlegen einen optionalen, „freundlichen" Namen erhalten:

```
thevault init --path C:\Vault --pass secret --name Testvault
```

Der Name wird in `vault.json` (`Name`) gespeichert und ist Teil des integritätsgeschützten Metadaten-MAC — er reist also mit dem Vault (anders als das nur lokal pro PC gespeicherte GUI-Label) und kann offline nicht unbemerkt geändert werden. Die GUI übernimmt diesen Namen nach dem ersten Öffnen automatisch in ihre lokalen Settings.

### Externer Private Key (`VAULT_KEYS` auf Wechseldatenträgern)

Pro Vault kann in der GUI festgelegt werden, dass der private Owner-Key auf externen Datenträgern liegt. Gesucht (und beim Anlegen erzeugt) wird unter `<Laufwerk>\VAULT_KEYS\<Name>\owner.key.json`, und zwar auf allen **bereiten Laufwerken außer dem Systemlaufwerk** (USB-Sticks, externe HDDs). Beim Öffnen gewinnt ein dort gefundener Key vor dem konfigurierten/Default-Pfad. Beim Anlegen mit aktivierter Option wird der Key direkt extern erzeugt; ist kein externes Laufwerk bereit, schlägt das Anlegen **bewusst fehl**, statt den geheimen Key still lokal abzulegen.

## Index-Architektur (Skalierung)

Der monolithische `index.enc` wurde aufgeteilt, damit Last nicht mehr mit der gesamten Historie bzw. der Gesamtzahl der Knoten skaliert:

- **`index.enc`** enthält nur noch die Benutzer (`Users`).
- **`journal/journal.log`** — append-only, verschlüsseltes Audit-Log (JSONL, ein AES-GCM-Record pro Zeile). Anhängen ist O(1); die Historie bläht den Index nicht mehr auf. Signaturen werden per `thevault verify` on demand geprüft (nicht mehr bei jedem Laden). Ein abgeschnittener letzter Record (Crash beim Anhängen) wird toleriert.
- **`segments/<hash(dirPfad)>.seg`** — der Knotenindex ist nach Verzeichnis segmentiert. Ein Knoten liegt in genau einem Segment (dem seines `ParentPath`). Operationen laden nur die berührten Segmente lazy und schreiben nur diese zurück (`VaultNodeStore`).

**Objekt-Lebenszyklus (1:1-Ownership):** `copy` dupliziert seit dem Umbau den zugrunde liegenden Blob (mit identischem File-Key, damit Rechte/KeySlots gültig bleiben), statt ihn zu teilen. Dadurch besitzt jeder Knoten genau ein Objekt, und verwaiste Blobs können beim Ersetzen/Verschieben/Löschen direkt entfernt werden — ohne globalen Scan des Knotenindex.

Neuer Befehl:

```
thevault verify --path C:\Vault --pass secret
```

prüft alle Journal-Signaturen und meldet Manipulationen.

## Interaktiver Modus der CLI (REPL)

Neben den Einzelkommandos bietet die CLI eine REPL (`thevault repl` / `shell`): eine zeilenbasierte Shell mit virtuellem Arbeitsverzeichnis (`cd`, `ls`, `cat`, `import`, `export`, `mkdir`, `grant`, …). `--script <datei>` liest Befehle aus einer Datei statt von stdin.

## GUI (TheVault.WinForms)

Die WinForms-GUI baut ausschließlich auf `TheVault.Api` auf. Alle Dialoge halten **Designer und Code-Behind strikt getrennt**: die `.Designer.cs`-Datei enthält nur Steuerelement-Deklaration, Layout und Event-Verdrahtung, die gesamte Logik liegt im zugehörigen `.cs`.

### Startup-Wizard

- Drei Schritte (Modus → Verbindung → Zusammenfassung) mit **Back-Button** (ab Schritt 2 sichtbar).
- **Optional/abschaltbar:** Checkbox „Don't show this wizard on startup" bzw. Toggle in den App-Einstellungen. Ist er deaktiviert, öffnet die GUI den kompakten Öffnen-Dialog, vorbefüllt mit dem zuletzt geöffneten Vault.
- Startparameter: ein als Argument übergebener Ordnerpfad wird direkt als Vault geöffnet.
- Beim Anlegen werden die App-Defaults (Kompression, externer Key) vorbelegt.

### Einstellungs-Dialoge

- **Vault Settings** (`Session → Vault Settings...`): Vault-Name editieren (schreibt via `SetVaultName` in `vault.json`), externer-Key-Flag (lokal pro Vault), Read-only-Infos, sowie **Change Vault Password / Change Key Password / Verify Integrity / Repair**. Nach einer Passwort-Rotation baut das Hauptfenster die Session mit den neuen Credentials neu auf.
- **Application Settings** (`Session → Application Settings...`): Wizard-beim-Start, Fenster-Layout merken, Verify beim Öffnen, Auto-Lock-Minuten, Defaults für neue Vaults, und Verwaltung der Recent-Vaults-Liste (entfernen/leeren).

App-weite Einstellungen liegen in `%LocalAppData%\TheVault\winforms-ui-state.json` (`UiStateStore`/`AppUiState`).

### Sicherheits-/Komfort-Features

- **Auto-Lock:** nach konfigurierbarer Inaktivität wird die Session gesperrt und das Vault-Passwort erneut verlangt (Eingabe-Tracking via `IMessageFilter`). Hinweis: sperrt die UI, löscht aber keine In-Memory-Secrets.
- **Sicheres Temp-Löschen:** beim externen Öffnen von Dateien entstehen entschlüsselte Klartext-Kopien unter `%TEMP%\TheVault.GUI`; diese werden vor dem Löschen mit Zufallsbytes überschrieben (beim Schließen, beim Beenden und beim Start-Cleanup).
- **Verify beim Öffnen:** optionale Einstellung, die direkt nach dem Öffnen Journal-Chain + Freshness-Manifest prüft und bei einem reparierbaren Fehler Repair anbietet.
- **Recent Vaults** im Session-Menü für den Schnellzugriff.
