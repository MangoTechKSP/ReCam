# Language packs

Fresh installs use English. Open **Settings** to choose another language or Auto to follow KSP. Unsupported languages fall back to English. The exporter accepts `--lang pl` or `RECAM_LANG`. Use `--lang auto` to follow the system language.

| Language | Code | Language | Code |
| --- | --- | --- | --- |
| Simplified Chinese | zh-cn | Spanish | es |
| English | en | French | fr |
| Traditional Chinese | zh-tw | Italian | it |
| Japanese | ja | Portuguese | pt |
| Russian | ru | Korean | ko |
| German | de | Polish | pl |

## Add a translation

1. Create a UTF-8 file such as `nl.tsv` in `GameData/ReCam/PluginData/Languages`. Name regional overrides with a hyphen, for example `nl-NL.tsv`.
2. Separate each English label or original Chinese key from its translation with one tab. Use the original key for ambiguous labels. Keep numbered placeholders such as `{0}` and `{1:F1}` intact. Leave configuration keys and filenames unchanged.
3. Select **Settings → Reload translations** and pick the language. Regional entries override base entries. Missing or invalid entries retain the built-in translation or English.

## Contribute

The [built-in tables](https://github.com/MangoTechKSP/ReCam/tree/main/Source/ReCam/Language) use UTF-8. Column order is `zh-cn, en, zh-tw, ja, ru, de, es, fr, it, pt, ko, pl`. Keep source keys unique. On Windows with the .NET Framework 4.7.2 targeting pack, run these tests without KSP.

```powershell
dotnet build Tests/Language/LanguageTests.csproj -c Release
& ./Tests/Language/bin/Release/net472/LanguageTests.exe
```

Preset names, file paths, user input and AI conversations retain their original spelling. Telemetry uses short aviation labels. Install the appropriate system fonts for community languages.
