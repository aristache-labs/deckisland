# Reading progress

Track a book and a page goal. Open the module page to edit the goal, or add its passive readout to the compact island and bind the advance and undo commands. Data is saved locally.

From the repository root, build the separate package:

```powershell
dotnet restore mods/reading-progress/DeckIsland.ReadingProgress.csproj
dotnet msbuild mods/reading-progress/DeckIsland.ReadingProgress.csproj -t:GetModulePackage -p:Configuration=Release
```

Copy the module directory from the build’s `package` folder into the folder shown in **Settings → Modules**, refresh, and enable the module there.

Ported from [BrimDeck](https://github.com/MoFeng2223/BrimDeck).
