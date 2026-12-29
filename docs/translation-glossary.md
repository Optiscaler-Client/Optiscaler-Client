# Translation Glossary & Localization Workflow

This document is the reference for translators and contributors updating the 15
`Languages/Strings.*.axaml` dictionaries. The app loads exactly one language dictionary at a
time, so every key must exist in every file; missing keys render as empty text rather than
falling back to English.

## New key workflow

1. Pick a descriptive key matching `Txt<Area><Action><Kind>` (format strings end in `Format`,
   e.g. `TxtCacheImportFsr4ErrorFormat`).
2. Add it to every language file with the helper (run from the repo root):

   ```bash
   python3 scripts/add-localization-key.py TxtCacheExampleTitle "Example title"
   # With an explicit translation for one or more languages:
   python3 scripts/add-localization-key.py TxtCacheExampleTitle "Example title" \
       --translation tr="Örnek başlık" --translation de="Beispieltitel"
   ```

   * The script appends the entry before `</ResourceDictionary>` with the existing indentation and
     escapes `&`, `<`, `>`, and newlines as `&#10;`.
   * It refuses duplicate keys in any language file and writes nothing if validation fails.
   * By default non-English files receive the English text as a draft so parity stays green.
     Pass `--no-english-draft` (plus a `--translation` for every non-English language) when you
     want the tool to enforce complete translations.
3. Use the key in code/XAML. Error dialogs should keep a localized title/prefix and format the
   exception detail through `Helpers/UserErrorFormatter.cs` (`UserErrorFormatter.Format(...)` or
   `UserErrorFormatter.Describe(ex)`), which appends distinct inner-exception messages.
4. If a key is referenced from `assets/configs/help-pages.json`, use a `*Key` property
   (`titleKey`, `contentKey`, `labelKey`, `textKey`, `linkLabelKey`); `LocalizationTests` and
   `scripts/check-localization.py` verify that every referenced key exists in every language.
5. Run the checks:

   ```bash
   python3 scripts/check-localization.py
   python3 -m unittest discover -s tests/scripts -v
   dotnet test tests/Optiscaler-Client.Tests/Optiscaler-Client.Tests.csproj -c Release
   ```

Rules enforced by the checks:

* Exact same key set in all 15 files, no duplicate keys, no empty values.
* Format placeholders (`{0}`, `{1}`, …) must match English and keep the same order in every
  translation. Do not reorder `{0}`/`{1}` even if sentence grammar would prefer it.
* Use `&#10;` for newlines inside `<x:String>` values and `&amp;` for `&`.

## Keys intentionally identical to English

`scripts/check-localization.py` reports any translation that still equals the English value as a
soft warning, so untranslated strings stand out without blocking a PR. Only entries listed in
`ALLOW_SAME_AS_EN` are exempt, grouped with their rationale:

* Product/component names: OptiScaler, OptiPatcher, Fakenvapi, NukemFG, DLSS Enabler, Streamline,
  ReShade, HelixSR, RenoDX.
* Official storefront names: Steam, Epic, GOG.
* Graphics-technology acronyms and vendor labels: DLSS, FSR, XeSS, GPU, AMD, Intel, NVIDIA.
* Repository/community build identifiers (e.g. `danielblnc/DLSS-NR-on-AMD`) and frame-generation
  output labels made only of those tokens.

Do not add ordinary UI sentences or common verbs/options (Save, Cancel, Error, Enabled, Latest…)
to the allowlist — those are real translation debt. New exceptions need a short justification in a
comment next to the entry.

## Core glossary

Preferred terminology for the five recurring concepts. Brand and technology names (OptiScaler,
DLSS, FSR, XeSS, DLSS-G, FSR 4 Swap, ReShade, Streamline, NukemFG, Fakenvapi) stay in English.
Where a language commonly uses the English loanword in parentheses, both are listed; keep the
capitalization used elsewhere in that language file.

| Term | Türkçe | Deutsch | Español | Français | Italiano | Português (BR) | Русский | Українська | 日本語 | 한국어 | 简体中文 | 繁體中文 | Polski | Nederlands |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| upscaler | yükseltici (upscaler) | Upscaler / Hochskalierer | escalador | suréchantillonneur (upscaler) | upscaler / ricampionatore | upscaler / ampliador | апскейлер | апскейлер | アップスケーラー | 업스케일러 | 超分辨率 / 放大器 | 超解析度 / 放大技術 | upscaler / skaler | upscaler / opschaler |
| frame generation | kare oluşturma | Frame Generation / Bildgenerierung | generación de fotogramas | génération d’images | generazione fotogrammi | geração de quadros | генерация кадров | генерація кадрів | フレーム生成 | 프레임 생성 | 帧生成 | 影格生成 | generowanie klatek | framegeneratie |
| injection | enjeksiyon | Injektion | inyección | injection | iniezione | injeção | инъекция | ін'єкція | インジェクション | 주입 | 注入 | 注入 | wstrzykiwanie | injectie |
| profile | profil | Profil | perfil | profil | profilo | perfil | профиль | профіль | プロファイル | 프로필 | 配置方案 | 設定檔 / 設定方案 | profil | profiel |
| cache | önbellek | Cache / Zwischenspeicher | caché | cache | cache | cache | кэш | кеш | キャッシュ | 캐시 | 缓存 | 快取 | pamięć podręczna | cache |

Additional consistent terms used in the UI:

* **DLL swap / swap DLL**: tr "DLL değiştirme", de "DLL-Austausch", es "intercambio de DLL",
  fr "échange de DLL", it "scambio DLL", pt-BR "troca de DLL", ru "замена DLL",
  ja "DLL の差し替え", ko "DLL 교체", zh-CN "DLL 替换", zh-TW "DLL 替換".
* **spoofing**: tr "kimlik maskeleme (spoofing)", de "Spoofing / Vortäuschen",
  es "suplantación (spoofing)", fr "usurpation (spoofing)", it "spoofing / mascheramento",
  ru "подмена (spoofing)", ja "スプーフィング", ko "스푸핑", zh-CN "伪装 (spoofing)",
  zh-TW "偽裝 (spoofing)".
* **experimental**: tr "deneysel", de "experimentell", es "experimental", fr "expérimental",
  it "sperimentale", pt-BR "experimental", ru "экспериментальный", uk "експериментальний",
  ja "実験的", ko "실험적", zh-CN "实验性", zh-TW "實驗性".
