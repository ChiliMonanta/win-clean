# WinClean

Rensar tempfiler i Windows och visar vilka mappar som tar mest plats, så att du kan avinstallera eller flytta det som inte behövs.

## Ladda ner

Senaste versionen finns under [Releases](../../releases/latest): `WinClean-<version>-win-x64.exe` är appen, `winclean-cli-<version>-win-x64.exe` är konsolprogrammet. Båda är fristående och kräver ingen installation.

Filerna är inte signerade, så Windows varnar första gången. Välj *Mer info* och sedan *Kör ändå*. Kontrollsummor finns i `SHA256SUMS.txt`.

## Status

| Milstolpe | Innehåll | Status |
| --- | --- | --- |
| 1. Kärna | Skanning, rensning, skyddsregler, tester, konsolprogram | Klar |
| 2. Rensa-vyn | Avalonia-app med vyn Rensa | Klar |
| 3. Diskanalys | Mapplista med staplar, avbrytbar skanning, största filer | Klar |
| 4. Appar och leverans | Installerade program, tema, single-file-exe | Ej påbörjad |

## Projekt

```
src/WinClean.App     Avalonia-appen (MVVM).
src/WinClean.Core    Logik: rensning, diskanalys, skyddsregler. Inget UI.
src/WinClean.Cli     Enkelt konsolprogram för att prova kärnan.
tests/WinClean.Tests xUnit-tester.
```

Kräver .NET 10 SDK. Utvecklas i VS Code med C# Dev Kit.

## Bygga och testa

```
dotnet build WinClean.slnx
dotnet test WinClean.slnx
```

GitHub Actions bygger och testar på Windows vid varje push. Färdiga `WinClean.exe` (appen) och `winclean.exe` (konsolprogrammet) finns att ladda ner under fliken Actions.

Kör appen lokalt med `dotnet run --project src/WinClean.App`.

## Göra en release

1. Höj `<Version>` i `Directory.Build.props`, t.ex. till `0.2.0`.
2. Lägg till `release-notes/v0.2.0.md` med vad som är nytt.
3. Pusha till `main`.

Arbetsflödet `Release` testar, bygger båda programmen, skapar taggen `v0.2.0` och publicerar releasen med filerna. Det går också att pusha en tagg direkt (`git tag v0.2.0 && git push origin v0.2.0`). Finns releasen redan görs ingenting.

## Konsolprogrammet

```
winclean scan                        Visa tempkategorier och storlek
winclean clean --dry-run             Visa vad som skulle tas bort
winclean clean                       Rensa förvalda kategorier
winclean clean user-temp --yes       Rensa en kategori utan fråga
winclean analyze C:\Users --top 20   Största mappar och filer
```

## Säkerhet

- Bara filer inom kategoriernas egna mappar kan tas bort. Allt annat stoppas av `SafetyGuard`.
- Windows, Program Files, Dokument, Skrivbord, Bilder, OneDrive och liknande är skyddade.
- Länkar och junctions följs aldrig.
- Filer som ändrats de senaste 24 timmarna lämnas kvar som standard.
- För webbläsare rensas bara cachemappar, aldrig cookies, historik eller lösenord.
- Varje rensning loggas i `%LOCALAPPDATA%\WinClean\logs`.

## Licens

MIT
