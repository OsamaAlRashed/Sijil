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

## إعداد Google Drive (مرة وحدة)

Google ما بيسمح لأي تطبيق يوصل للدرايف إلا إذا كان مسجّل عندو. هالخطوة بيعملها صاحب التطبيق مرة وحدة.

1. افتح [Google Cloud Console](https://console.cloud.google.com) واعمل مشروع اسمو `Sijil`.
2. **APIs & Services › Library**: فعّل **Google Drive API**.
3. **OAuth consent screen** (أو Google Auth Platform › Branding/Audience/Data access): نوع External، اسم التطبيق سِجِل، إيميلك.
   الـ scopes: `drive.file` و`email`، وضيف `drive.readonly` كمان. بعدين **Publish app**.
   - `drive.file` مو حساس: أي حدا بينزّل التطبيق بيسجّل دخول بحسابو بدون أي تحذير وبدون حد لعدد المستخدمين.
   - `drive.readonly` بينطلب بس لما حدا يشغّل «نفّذ الطلبات يلي بيبعتها Claude» من الإعدادات. هو scope مقيّد، فبيطلع لهالشخص
     «التطبيق غير موثّق» مرة وحدة (Advanced › Continue)، وGoogle بيسمح بـ 100 شخص بس يعطوه طول عمر المشروع إلا إذا انعمل تحقق.
4. **Credentials › Create credentials › OAuth client ID**:
   - **للموبايل**: النوع **Android**، Package name `com.osamaalrashed.sijil`، SHA-1 `29:8D:EE:EB:61:B3:49:05:D3:D6:90:F0:92:88:C6:F1:CA:9A:5B:1A`.
     ما في شي تنسخو للتطبيق: Google بيعرف سِجِل من اسمو وتوقيعو. بالإعدادات اضغط «سجّل دخول بـ Google» وبيطلعلك اختيار الحساب.
   - **للابتوب (Windows/Mac)**: النوع **Desktop app**. ابني التطبيق بـ `-p:SijilGoogleClientId=… -p:SijilGoogleClientSecret=…`
     وبيصير مضمّن فيه، فما حدا بيكتب شي. (بدونها، بتنكتب من الإعدادات.)

سِجِل بيكتب بس بفولدر `Sijil` بـ My Drive، وبيقرأ ملفات الطلبات يلي بيعملها Claude.

## التذكيرات المتكررة

دوا 3 مرات باليوم لمدة 10 أيام، فيتامين كل يوم الساعة 9، مي كل ساعتين… من صفحة التذكيرات (الجرس بـ «اليوم») أو من شريط الأوامر:
`ذكرني بالدوا 3 مرات باليوم لمدة 10 أيام`، `ذكرني بالدوا الساعة 8 و 2 و 8 لمدة أسبوع`، `ذكرني اشرب مي كل ساعتين من بكرا`.
كل وقت بيرن كإشعار فيه «تم ✓» و«بعد 10 د». الأسبوع الجاي دايماً مجدول، فبيرن حتى لو ما فتحت التطبيق.

## ويدجت شريط الأوامر (Android)

اضغط مطوّل عالشاشة الرئيسية › Widgets › سِجِل › «شريط الأوامر». الشريط بيفتح سِجِل عشريط الأوامر جاهز للكتابة،
و«مهمة» و«ذكّرني» بيفتحوه مع الكلمة مكتوبة.

## المزامنة بدون سيرفر

كل جهاز بيكتب ملفاتو هو بس (`Sijil/events/{device}/{yyyy-MM}.jsonl`) وبيقرا ملفات غيرو.
ما في جهازين بيكتبوا نفس الملف، فما في تعارض. المزامنة بتصير لما تفتح التطبيق، وكل 5 دقايق وهو مفتوح، ولما تطلع منو.

## الربط مع Claude (Duet)

- سِجِل بيكتب `Sijil/claude/today.md`: الصلاة، الورد، المواعيد، المهام، والملاحظات المثبّتة. شو بيدخل فيه بتختارو من الإعدادات.
- Claude بيبعت طلباتو كملف جديد على Drive اسمو يبلّش بـ `SijilRequest` (وين ما كان، ونص عادي أو Google Doc)،
  وكل طلب بسطر: `موعد بكرا 5 مع أحمد`، `مهمة اشتري خبز قبل المغرب`، أو أي فكرة.
  المواعيد والمهام بتنضاف مباشرة، والباقي بيروح لصندوق الملاحظات بتاغ `claude`. كل ملف بيتنفّذ مرة وحدة، حتى لو عندك أكتر من جهاز.
- ليش ملف جديد ومو تعديل؟ موصّل Drive تبع Claude بيقدر يعمل ملفات بس ما بيعدّل ملفات عملها تطبيق تاني، وسِجِل ما بيقدر يمحي ملفات Claude.
- `Sijil/claude/inbox.md` لسا موجود للطلبات يلي بتكتبها بإيدك (`- [ ] …`).

جملة مفيدة تحطها بإعدادات Duet:
> كل صباح اقرأ `Sijil/claude/today.md` من Google Drive وحطّ ملخصه بالـ brief. وإذا طلبت منك شي لسِجِل، اعمل ملف نصي جديد على Drive اسمو `SijilRequest` مع التاريخ والوقت، وكل طلب بسطر.

## مصادر البيانات

- نص القرآن (الرسم العثماني): موسوعة القرآن الكريم (quranenc.com) عبر حزمة `quran-json`، رخصة CC BY-SA 4.0.
- التفسير الميسّر: مجمع الملك فهد لطباعة المصحف الشريف، عبر حزمة `@muslimjs/ar.muyassar`.
- الخطوط: IBM Plex Sans Arabic وIBM Plex Mono وAmiri، رخصة SIL Open Font License.
- أوقات الصلاة: محسوبة على الجهاز (خوارزمية PrayTimes)، ومضبوطة على جدول دبي الرسمي بفرق دقيقة.
