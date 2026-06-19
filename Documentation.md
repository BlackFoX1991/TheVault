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

### Kompression vor Verschlüsselung (Längen-Seitenkanal)

Dateiinhalte werden vor der Verschlüsselung mit LZMA2 komprimiert. Das spart Platz, aber: **Kompression-vor-Verschlüsselung kann über die Ciphertext-/Blob-Länge Informationen über den Klartext verraten** (Kompressionsrate). Für reinen At-Rest-Speicher ist das meist akzeptabel; wenn dieser Seitenkanal relevanter ist als die Speichergröße, kann die Kompression vaultweit deaktiviert werden:

```
thevault init --path C:\Vault --pass secret --no-compress
```

Die Einstellung wird in `vault.json` (`ContentCompression`) gespeichert, ist Teil des integritätsgeschützten Metadaten-MAC und gilt für alle nachfolgenden Schreibvorgänge in diesem Vault.

> Hinweis: Diese Änderungen brechen das Vault-Format bewusst (kein Rückwärtskompatibilitäts-Pfad). Bestehende Alt-Vaults müssen neu angelegt werden.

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
