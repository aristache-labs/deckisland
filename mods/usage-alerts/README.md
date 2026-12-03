# Usage alerts

Set a threshold for Codex usage. The module reads the host’s usage, media and system snapshots and posts at most one accepted alert for a usage window.

From the repository root, build the separate package:

```powershell
dotnet restore mods/usage-alerts/DeckIsland.UsageAlerts.csproj
dotnet msbuild mods/usage-alerts/DeckIsland.UsageAlerts.csproj -t:GetModulePackage -p:Configuration=Release
```

Copy the module directory from the build’s `package` folder into the folder shown in **Settings → Modules**, refresh, and enable the module there.

Ported from [BrimDeck](https://github.com/MoFeng2223/BrimDeck).
