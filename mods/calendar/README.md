# Calendar

Manage local events and reminders from the module page. The Chinese interface can show optional lunar dates calculated offline. Events stay in the module’s data folder.

From the repository root, build the separate package:

```powershell
dotnet restore mods/calendar/DeckIsland.Calendar.csproj
dotnet msbuild mods/calendar/DeckIsland.Calendar.csproj -t:GetModulePackage -p:Configuration=Release
```

Copy the module directory from the build’s `package` folder into the folder shown in **Settings → Modules**, refresh, and enable the module there.

Ported from [BrimDeck](https://github.com/MoFeng2223/BrimDeck).
