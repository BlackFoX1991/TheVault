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
