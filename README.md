# ميرا للكمبيوتر

ميرا بتعرض الكلام العربي أثناء المحادثة. نسخة ويندوز 11 بتشتغل على أجهزة x64، وملفات التشغيل والنموذج المحلي موجودة في نفس الحزمة.

1. فكّي ضغط الحزمة كاملة وشغّلي `Mira.exe` من المجلد الناتج.
2. افتحي المكالمة في تطبيق ديسكورد، واختاري **ديسكورد** في ميرا. لو عايزة تكتبي كلام من الغرفة، اختاري **الميكروفون**.
3. اختاري **ميرا المحلي** أو **جوجل عبر Chrome** أو **Microsoft Azure** من **محرك الكتابة** واضغطي **ابدأي الكتابة**. لتبديل المحرك، أوقفي الكتابة واختاري المحرك التاني. السجل بيفضل موجود.
4. الكلام اللي لسه بيتكتب بيظهر تحت **نص مبدئي**. زر **آخر الكلام** يرجّعك لآخر سطر لو رجعتي تقري سطور أقدم.
5. تقدري تكبّري الخط أو تثبّتي ميرا فوق ديسكورد. احفظي النص كملف أو انسخيه قبل ما تقفلي البرنامج لو عايزة ترجعي له.

## الكتابة مع جوجل

اختاري **جوجل عبر Chrome** واضغطي **ابدأي الكتابة**. ميرا تستخدم التعرف على الكلام في Chrome بالعربي المصري. الطريقة تحتاج إنترنت وChrome إصدار 135 أو أحدث، وتشتغل من غير حساب Google Cloud أو تسجيل دخول. Chrome بيشتغل في الخلفية بياخد صوت المصدر المختار، والكتابة بتظهر في نافذة ميرا. [دعم مصادر الصوت في Chrome](https://developer.chrome.com/blog/chrome-135-beta#add_mediastreamtrack_support_to_the_web_speech_api)

## تفعيل Microsoft Azure

1. من حساب Azure جهّزي مورد **Speech**. من صفحة **Keys and Endpoint** هاتي مفتاح المورد والمنطقة، مثل `westeurope`. [دليل Microsoft](https://learn.microsoft.com/en-us/azure/ai-services/speech-service/get-started-speech-to-text)
2. في ميرا اختاري **Microsoft Azure** ثم **إعداد الخدمة** واكتبي المنطقة والمفتاح. المفتاح المكتوب في ميرا بيفضل في ذاكرة الجلسة. تكاملات التشغيل الآلي تقدر توفره بمتغير البيئة `MIRA_AZURE_SPEECH_KEY`.

المحرك المحلي هو الاختيار عند فتح البرنامج. مع جوجل أو مايكروسوفت، صوت المصدر المختار بيتبعت للخدمة اللي شغّلتيها أثناء جلسة الكتابة. [تسعير Microsoft](https://azure.microsoft.com/pricing/details/cognitive-services/speech-services/)

## Build from source

Mira uses C# and WPF on .NET 8. The Discord source uses WASAPI process loopback with the Discord desktop process tree. The microphone uses the default Windows capture endpoint. The engine choices are Moonshine on-device, Chrome Web Speech and the Azure Speech SDK. The Chrome adapter serves a private WebSocket on the loopback interface for each active session. [Microsoft Application Loopback sample](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/) · [Moonshine Voice API](https://moonshine-voice.readthedocs.io/en/latest/api/classes/)

From the repository root on Windows x64, with .NET SDK 8 installed:

```powershell
powershell -ExecutionPolicy Bypass -File desktop\fetch-runtime.ps1
dotnet publish desktop\Mira.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o desktop\dist\Mira-Windows-x64
```
