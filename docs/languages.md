# ReCam 语言包 / Language packs

在 **A / 文** 选择自动或指定语言。自动模式跟随 KSP，遇到不支持的语言时使用英文。独立视频工具跟随系统语言，也可以用 `ReCam.Export.exe --lang pl --help` 或环境变量 `RECAM_LANG` 指定语言。

In **A / 文**, choose Auto to follow the KSP language or select a language explicitly. The video exporter follows the system language. Override it with `--lang` or the `RECAM_LANG` environment variable.

| Language | Code | Language | Code |
| --- | --- | --- | --- |
| 简体中文 | zh-cn | Español | es |
| English | en | Français | fr |
| 繁體中文 | zh-tw | Italiano | it |
| 日本語 | ja | Português | pt |
| Русский | ru | 한국어 | ko |
| Deutsch | de | Polski | pl |

## 给游戏添加翻译 / Add a translation

1. 在游戏目录建立 `GameData/ReCam/PluginData/Languages`，新建 UTF-8 文件，例如 `nl.tsv`。地区用连字符分隔，例如 `nl-NL.tsv`。
2. 每行输入中文键或英文标签、一个制表符以及对应的译文。保留 `{0}`、`{1:F1}` 等占位符，可按目标语言语序移动。不要改动配置键或文件名。
3. 打开 **A / 文 → 重新加载语言包**。选择新语言即可。先读取通用文件，再应用地区译文。缺少词条或格式无效时保留原译文。

1. Create a UTF-8 file such as `nl.tsv` in `GameData/ReCam/PluginData/Languages`. For regional overrides use a name such as `nl-NL.tsv`.
2. Each line has two fields separated by a single tab. Use a Chinese source key or an English label in the first field. Prefer the Chinese key if English labels collide. Keep numbered placeholders intact, including numeric formats.
3. Select **A / 文 → Reload translations**. Pick the new language. Regional overrides take priority over the base language. Missing entries fall back to the built-in translation or to English.

```tsv
镜头	Objectief
Filters	Filters
已载入 {0} 帧，共 {1} 秒。	{0} sleutelbeelden geladen over {1} s.
```

## 贡献内置翻译 / Contribute

[内置词表 / Built-in tables](https://github.com/MangoTechKSP/ReCam/tree/main/Source/ReCam/Language) use UTF-8. Column order is `zh-cn, en, zh-tw, ja, ru, de, es, fr, it, pt, ko, pl`. Keep each source key unique. To test from the source root on Windows with the .NET Framework 4.7.2 targeting pack, run the following commands. No KSP installation is needed for this test.

```powershell
dotnet build Tests/Language/LanguageTests.csproj -c Release
& ./Tests/Language/bin/Release/net472/LanguageTests.exe
```

应用界面和工具消息使用内置词表。第三方预设名、文件路径、用户输入和 AI 对话保留原文，遥测画面沿用简短的航电缩写。社区翻译需要系统安装相应字体。

Preset names, file paths, user input and AI conversation text retain their original spelling. The telemetry overlay uses short aviation labels. Install the appropriate system fonts for community languages.
