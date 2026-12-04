# تعديلات روّنق على المشروع الأصلي

**المالك: حمدي خالد.** هذا المشروع نسخة معدّلة من مشروع Cicada (رخصة Apache-2.0، الإصدار 1.11.0). ملف `NOTICE` في الجذر و`licenses/NOTICE.txt` في الحزمة يحملان الإشعار الأصلي، و`licenses/LICENSE` يحمل نص رخصة Apache-2.0 كاملًا. لم يُحذف أي إشعار أصلي.

هذا الملف هو إشعار الملفات المعدّلة المطلوب في البند 4(ب) من رخصة Apache-2.0: كل ملف تحت مسار `windows/` أو `android/` أو `bridge/` أو `Resources/` أو `Tests/` أو `.github/` ورد في القائمة أدناه قد عُدّل أو أُضيف.

## ما تغيّر

1. **الاسم والهوية.** اسم التطبيق الظاهر في كل مكان صار «روّنق» (Rawnaq): النصوص، وعنوان النافذة، واسم الملف التنفيذي، واسم مجلد التثبيت، ومجلد البدء، وملف السجل، وبيانات ملف exe (Product / AssemblyTitle / Description / Company / Copyright). ملفات المشروع الداخلية صارت `Rawnaq.Core`.
2. **الملكية.** حقول المؤلف صارت `تعديل: حمدي خالد` و`إنشاء: حمدي خالد`، والحقوق `© 2026 Hamdi Khaled`. لا كلمة «مؤلف» ولا Author في أي واجهة.
3. **الاستقلال.** قُطع كل مسار يصل بالمشروع إلى مشروعه الأصلي أو إلى خدمة خارجية لا تلزمنا:
   - لا مترجم Google احتياطي؛ الترجمة تكون من الخدمة التي يضبطها المستخدم فقط.
   - لا تنزيل تلقائي لتعريف الصوت الوهمي (VB-CABLE) من موقع الشركة؛ يُطلب تثبيته يدويًا.
   - خدمة Ling لم تعد معروضة في قائمة الخدمات، وأي إعداد قديم باسمها ينتقل إلى الخدمة الافتراضية عند التحميل.
   - معرّفات التشغيل والريجستري صارت خاصة بنا (`com.seemoova.rawnaq`، Publisher: Hamdi Khaled).
   - روابط المساعدة والتحديث تشير إلى مستودعنا `github.com/seemoova-source/rawnaq` وحده.
4. **البناء والنشر.** حُذفت ملفات الرموز (pdb) من الحزمة، وتُنسخ الترخيصات والإشعارات مع كل إصدار، وأُضيف هذا الملف معها.
5. **العربية.** ترجمة عربية كاملة للواجهة (344 نصًا) مع ضبط الجمع واتجاه RTL.

## English

**Owner: Hamdi Khaled.** This is a modified version of Cicada 1.11.0 (Apache-2.0). The original notices are kept unchanged in `NOTICE` and in `licenses/NOTICE.txt`, and the full Apache-2.0 text ships as `licenses/LICENSE`.

This file is the modified-files notice required by section 4(b) of the Apache License 2.0: every file under `windows/`, `android/`, `bridge/`, `Resources/`, `Tests/` or `.github/` listed below was changed or added.

Changes, in short: the app is renamed to Rawnaq everywhere (UI, executable, install folder, logs, exe metadata, assembly names); the owner fields read "Modified by / Created by: Hamdi Khaled" and "© 2026 Hamdi Khaled" with no Author label; every path back to the upstream project or to an outside service we do not need is cut (no Google translate fallback, no VB-CABLE download, Ling no longer offered and old settings migrated, our own mutex and publisher, our own help and update links); the release zip ships without debug symbols and with the licence notices; the interface is fully translated into Arabic with RTL support.

## الملفات المعدّلة / Modified files

- `"bridge/\330\252\330\264\330\272\331\212\331\204-\330\261\331\210\331\221\331\206\331\202-\330\250\330\261\331\212\330\257\330\254.bat"`
- `"bridge/\330\257\331\204\331\212\331\204-\330\247\331\204\330\252\330\264\330\272\331\212\331\204.html"`
- `"bridge/\330\257\331\204\331\212\331\204-\330\247\331\204\330\252\330\264\330\272\331\212\331\204.png"`
- `.gitattributes`
- `.github/workflows/build.yml`
- `.github/workflows/linux.yml`
- `.github/workflows/release.yml`
- `.github/workflows/windows.yml`
- `NOTICE`
- `Resources/ar.lproj/Localizable.strings`
- `Resources/en.lproj/InfoPlist.strings`
- `Resources/en.lproj/Localizable.strings`
- `Resources/ja.lproj/InfoPlist.strings`
- `Resources/ja.lproj/Localizable.strings`
- `Resources/ko.lproj/InfoPlist.strings`
- `Resources/ko.lproj/Localizable.strings`
- `Resources/zh-Hans.lproj/InfoPlist.strings`
- `Resources/zh-Hans.lproj/Localizable.strings`
- `Tests/fixtures/folder-export/frontmatter.md`
- `android/app/src/main/kotlin/com/wquguru/cicada/OnboardingActivity.kt`
- `android/app/src/main/res/drawable-night/ic_launcher_monochrome.xml`
- `android/app/src/main/res/drawable/ic_launcher_background.xml`
- `android/app/src/main/res/drawable/ic_launcher_foreground.xml`
- `android/app/src/main/res/drawable/ic_launcher_monochrome.xml`
- `android/app/src/main/res/mipmap-anydpi-v26/ic_launcher.xml`
- `android/app/src/main/res/mipmap-anydpi-v26/ic_launcher_round.xml`
- `android/app/src/main/res/mipmap-hdpi/ic_launcher.png`
- `android/app/src/main/res/mipmap-hdpi/ic_launcher_background.png`
- `android/app/src/main/res/mipmap-hdpi/ic_launcher_foreground.png`
- `android/app/src/main/res/mipmap-hdpi/ic_launcher_monochrome.png`
- `android/app/src/main/res/mipmap-hdpi/ic_launcher_round.png`
- `android/app/src/main/res/mipmap-mdpi/ic_launcher.png`
- `android/app/src/main/res/mipmap-mdpi/ic_launcher_background.png`
- `android/app/src/main/res/mipmap-mdpi/ic_launcher_foreground.png`
- `android/app/src/main/res/mipmap-mdpi/ic_launcher_monochrome.png`
- `android/app/src/main/res/mipmap-mdpi/ic_launcher_round.png`
- `android/app/src/main/res/mipmap-xhdpi/ic_launcher.png`
- `android/app/src/main/res/mipmap-xhdpi/ic_launcher_background.png`
- `android/app/src/main/res/mipmap-xhdpi/ic_launcher_foreground.png`
- `android/app/src/main/res/mipmap-xhdpi/ic_launcher_monochrome.png`
- `android/app/src/main/res/mipmap-xhdpi/ic_launcher_round.png`
- `android/app/src/main/res/mipmap-xxhdpi/ic_launcher.png`
- `android/app/src/main/res/mipmap-xxhdpi/ic_launcher_background.png`
- `android/app/src/main/res/mipmap-xxhdpi/ic_launcher_foreground.png`
- `android/app/src/main/res/mipmap-xxhdpi/ic_launcher_monochrome.png`
- `android/app/src/main/res/mipmap-xxhdpi/ic_launcher_round.png`
- `android/app/src/main/res/mipmap-xxxhdpi/ic_launcher.png`
- `android/app/src/main/res/mipmap-xxxhdpi/ic_launcher_background.png`
- `android/app/src/main/res/mipmap-xxxhdpi/ic_launcher_foreground.png`
- `android/app/src/main/res/mipmap-xxxhdpi/ic_launcher_monochrome.png`
- `android/app/src/main/res/mipmap-xxxhdpi/ic_launcher_round.png`
- `android/cli/src/main/kotlin/cicada/cli/ProviderTests.kt`
- `android/core/src/main/kotlin/cicada/Providers.kt`
- `bridge/README.ar.md`
- `bridge/rawnaq_bridge.py`
- `bridge/requirements.txt`
- `windows/src/Cicada.Core/AICheck.cs`
- `windows/src/Cicada.Core/AIProviders.cs`
- `windows/src/Cicada.Core/Cicada.Core.csproj`
- `windows/src/Cicada.Core/FolderExport.cs`
- `windows/src/Cicada.Core/Ling.cs`
- `windows/src/Cicada.Core/Settings.cs`
- `windows/src/Cicada.Core/Setup.cs`
- `windows/src/Cicada.Core/Share.cs`
- `windows/src/Cicada.Core/Speak.cs`
- `windows/src/Cicada.Core/Support.cs`
- `windows/src/Cicada.Core/Translator.cs`
- `windows/src/Cicada.Core/UpdateChecker.cs`
- `windows/src/Cicada/App.cs`
- `windows/src/Cicada/Assets/cicada.ico`
- `windows/src/Cicada/Assets/rawnaq.ico`
- `windows/src/Cicada/Cicada.csproj`
- `windows/src/Cicada/Install.cs`
- `windows/src/Cicada/MainWindow.cs`
- `windows/src/Cicada/Onboarding.cs`
- `windows/src/Cicada/Platform.cs`
- `windows/src/Cicada/SettingsWindow.cs`
- `windows/src/Cicada/ShareDialog.cs`
- `windows/src/Cicada/Speaking.cs`
- `windows/src/Cicada/Ui.cs`
- `windows/tests/Cicada.Tests/Program.cs`
