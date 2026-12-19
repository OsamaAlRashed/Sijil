# سِجِل · Sijil

دماغ تاني شخصي: الصلاة، المواعيد، المهام، الملاحظات، ورد القرآن مع التفسير، والخزنة.
التطبيق محلي على جهازك، ومتزامن عبر Google Drive، ومربوط مع Claude (Duet).

## الفكرة الأساسية

كل شي بيصير بالتطبيق بينحفظ كـ **حدث** (event) بسجل واحد ما بينمسح منه شي: `prayer.marked`، `notes.captured`، `quran.wird_read`…
الشاشات والتقارير والمزامنة وملخص Claude كلهم بيقروا من هالسجل.

## التقسيم

```
src/
  Sijil.Core             سجل الأحداث، SijilResult، الساعة، هوية الجهاز، التواريخ بالعربي
  Sijil.Storage.Sqlite   السجل بملف SQLite على الجهاز
  Sijil.Prayer           أوقات الصلاة (offline)، التأشير، التنبيهات المتصاعدة
  Sijil.Quran            خطة الختمة، الورد، ونص القرآن والتفسير الميسّر (مضمّنين)
  Sijil.Agenda           المواعيد والمهام، وكشف التقاطع مع الصلاة
  Sijil.Notes            الملاحظات، التاغات، صندوق الوارد، ربط الآيات
  Sijil.Reports          تقارير اليوم والأسبوع والشهر، وسلسلة الالتزام
  Sijil.Commands         شريط الأوامر: «موعد بكرا 5 مع أحمد بالمول»
  Sijil.Sync             مزامنة Google Drive أو فولدر، وملخص Claude وصندوق طلباته
  Sijil.Vault            الخزنة المشفّرة (معزولة: ولا مشروع بيشوفها)
  Sijil.App              تطبيق .NET MAUI Blazor Hybrid (Android، iPhone، Windows، Mac)
tests/
  Sijil.Core.Tests · Sijil.Prayer.Tests · Sijil.Modules.Tests
```

كل موديول إلو نفس الترتيب: `Abstractions/`، `Events/`، `Models/`، `Services/`، `DependencyInjection/`،
وبينضاف بسطر وحدة: `services.AddSijilPrayer()`.

## قواعد البناء

- **الأحداث ما بتتغيّر بعد ما تنشحن.** إذا تغيّر شكل حدث، منضيف version جديدة، لأن السجلات القديمة على Drive لسا فيها الشكل القديم.
- **الأخطاء المتوقعة بترجع كـ `SijilResult`**، والـ exceptions بس للـ bugs.
- **الوقت دايماً من `IDateTimeProvider`**، مشان الاختبارات تتحكم فيه.
- **الخزنة ما بتمر بسجل الأحداث أبداً.** `Sijil.Sync` ما بيعمل reference لـ `Sijil.Vault`، فملخص Claude ما بيقدر يوصلها حتى بالغلط. نسختها على Drive ملف مشفّر بس.

## التشغيل على اللابتوب

```powershell
dotnet workload install maui
dotnet test                                    # الاختبارات
dotnet build src/Sijil.App -f net10.0-windows10.0.19041.0
```

أو افتح `Sijil.sln` بـ Visual Studio 2022 (17.14+) واختار `Sijil.App`.

## تصدير التطبيق

### Android (APK تنزّلو على موبايلك)

```powershell
dotnet publish src/Sijil.App -f net10.0-android -c Release -p:AndroidPackageFormat=apk
```

الملف بيطلع بـ `src/Sijil.App/bin/Release/net10.0-android/publish/com.osamaalrashed.sijil-Signed.apk`.
انقلو للموبايل وثبّتو (لازم تسمح بالتثبيت من مصادر غير معروفة).
بأول تشغيل، اسمح بالإشعارات، ومن إعدادات أندرويد اسمح بـ «Alarms & reminders» للتطبيق مشان التنبيهات تجي بوقتها بالضبط.

> للنشر على Google Play لاحقاً: بدك keystore خاص فيك، وصلاحية `USE_EXACT_ALARM` بدها تبرير بالمراجعة.

### Windows

```powershell
dotnet publish src/Sijil.App -f net10.0-windows10.0.19041.0 -c Release -p:WindowsPackageType=None -p:SelfContained=true -p:RuntimeIdentifier=win-x64
```

بيطلع فولدر فيه `Sijil.App.exe` جاهز. على ويندوز ما في تنبيهات صلاة (الموبايل بيتكفّل فيها)، بس كل شي تاني شغّال.

### iPhone وMac

بدهن Mac فيه Xcode وحساب Apple Developer. الكود جاهز، بس ما تجرّب.

## التحديثات (بدون لابتوب)

كل push على `main` بيشغّل `.github/workflows/release.yml`:

1. بيشغّل الاختبارات. إذا فشل شي، بيوقف وبيفتح issue فيه الأخطاء.
2. بيبني APK موقّع بنفس المفتاح دايماً، فبينزل فوق النسخة القديمة وما بتضيع بياناتك.
3. بيعمل release اسمو `v1.0.{رقم التشغيل}` وبيحط فيه `Sijil-1.0.N.apk`.

التطبيق بيفحص آخر release مرتين باليوم. إذا في نسخة أحدث بيطلعلك تنبيه بـ «اليوم»، وزر «نزّلها» بالإعدادات. بتنزّل الـ APK وبتفتحه وبيتحدّث.

**مرة وحدة بس:** حط سر التوقيع بـ GitHub: Settings › Secrets and variables › Actions › New repository secret، والاسم `SIJIL_SIGNING_KEY`.
المفتاح نفسه موجود مشفّر بـ `build/android/sijil.keystore.enc`، والسر هو يلي بيفتحه. **احفظ السر بالخزنة**: إذا ضاع ما بتقدر تحدّث فوق النسخة المنزّلة، وبتضطر تحذف التطبيق وترجّع بياناتك من Drive.

## إعداد Google Drive (مرة وحدة، 5 دقايق)

1. افتح [Google Cloud Console](https://console.cloud.google.com) واعمل مشروع جديد اسمو `Sijil`.
2. **APIs & Services › Library**: فعّل **Google Drive API**.
3. **OAuth consent screen**: نوع External، اسم التطبيق سِجِل، ضيف إيميلك. الـ scopes: `drive.file` و`openid` و`email`.
   بعدين اضغط **Publish app** (لـ Production): `drive.file` مو scope حساس، فما بدها مراجعة، وبيضل تسجيل الدخول شغّال بدون ما ينتهي كل أسبوع.
4. **Credentials › Create credentials › OAuth client ID**، النوع **Desktop app**.
5. انسخ الـ Client ID والـ Client Secret لإعدادات سِجِل › المزامنة › Google Drive، وسجّل دخول. اعمل نفس الشي على كل جهاز.

سِجِل بيشوف بس الملفات يلي عملها هو، بفولدر `Sijil` بـ My Drive. ما بيقدر يقرا أي شي تاني على الدرايف.

## المزامنة بدون سيرفر

كل جهاز بيكتب ملفاتو هو بس (`Sijil/events/{device}/{yyyy-MM}.jsonl`) وبيقرا ملفات غيرو.
ما في جهازين بيكتبوا نفس الملف، فما في تعارض. المزامنة بتصير لما تفتح التطبيق، وكل 5 دقايق وهو مفتوح، ولما تطلع منو.

## الربط مع Claude (Duet)

- سِجِل بيكتب `Sijil/claude/today.md`: الصلاة، الورد، المواعيد، المهام، والملاحظات المثبّتة. شو بيدخل فيه بتختارو من الإعدادات.
- Claude بيكتب طلباته بـ `Sijil/claude/inbox.md`، كل طلب بسطر: `- [ ] موعد بكرا 5 مع أحمد`.
  المواعيد والمهام بتنضاف مباشرة، وأي شي تاني بيروح لصندوق الملاحظات بتاغ `claude`، وبيتأشّر السطر `[x]`.

جملة مفيدة تحطها بإعدادات Duet:
> كل صباح اقرأ `Sijil/claude/today.md` من Google Drive وحطّ ملخصه بالـ brief. وإذا طلبت منك موعد أو مهمة لسِجِل، ضيفها كسطر `- [ ] …` بـ `Sijil/claude/inbox.md`.

## مصادر البيانات

- نص القرآن (الرسم العثماني): موسوعة القرآن الكريم (quranenc.com) عبر حزمة `quran-json`، رخصة CC BY-SA 4.0.
- التفسير الميسّر: مجمع الملك فهد لطباعة المصحف الشريف، عبر حزمة `@muslimjs/ar.muyassar`.
- الخطوط: IBM Plex Sans Arabic وIBM Plex Mono وAmiri، رخصة SIL Open Font License.
- أوقات الصلاة: محسوبة على الجهاز (خوارزمية PrayTimes)، ومضبوطة على جدول دبي الرسمي بفرق دقيقة.
