<div align="center">

<img src="assets/icon.png" alt="Mira Desktop Icon" width="108" />

# ميرا للكمبيوتر · Mira Desktop

### كتابة فورية ذكية للمحادثات والصوت على ويندوز 11 — مجانية، سريعة، وتصميم Obsidian عصري

[![Release](https://img.shields.io/github/v/release/AboElsid/mira-desktop?style=for-the-badge&color=C7F464&labelColor=0F291E&logo=github)](https://github.com/AboElsid/mira-desktop/releases/latest)
[![Platform](https://img.shields.io/badge/Windows_11-x64-173F2E?style=for-the-badge&logo=windows&logoColor=C7F464)](https://github.com/AboElsid/mira-desktop/releases/latest)
[![.NET 8](https://img.shields.io/badge/.NET_8-WPF-0F291E?style=for-the-badge&logo=dotnet&logoColor=C7F464)](#build-from-source)
[![Languages](https://img.shields.io/badge/العربية_المصرية_%7C_فصحى_%7C_EN-16794B?style=for-the-badge)](#محركات-الكتابة)

<br />

**[⬇️ تحميل أحدث نسخة جاهزة (Mira v2.0.0 — Windows x64)](https://github.com/AboElsid/mira-desktop/releases/latest)**

<br />

<img src="assets/preview.png" alt="Mira Desktop Obsidian UI Preview" width="900" />

</div>

---

<div dir="rtl">

## ✨ ليه ميرا؟

**ميرا** برنامج خفيف ومجاني لويندوز 11 بيحوّل الكلام المباشر لنص فوري قدامك أثناء المكالمات أو الفيديوهات — سواء من **ديسكورد** أو **صوت الجهاز كله** (يوتيوب، ألعاب، Zoom، Meet) أو **الميكروفون** — بدقة عالية جدًا في **العامية المصرية** والفصحى والإنجليزية.

### 🚀 أبرز المميزات

- **🎧 3 مصادر صوت فورية:**
  - **ديسكورد مباشرة** (WASAPI Process Loopback — بيلقط صوت ديسكورد لوحده من غير صوت الألعاب أو البرامج التانية).
  - **صوت الجهاز كله** (لأي فيديو، بث مباشر، لعبة، أو مكالمة متصفح).
  - **الميكروفون** (لالتقاط الكلام من الغرفة).
- **🎨 واجهة Obsidian Emerald متكاملة:**
  - نافذة حتة واحدة من غير شريط ويندوز التقليدي، خط **Cairo** للواجهة و**IBM Plex Sans Arabic** للنص المباشر.
  - تبديل فوري بين **الوضع الليلي** و**الوضع النهاري** (`Ctrl+D`).
  - **Equalizer حي** بيتحرك مع الصوت + عدّاد مدة الجلسة.
- **🪟 وضع الشريط العائم (Floating Overlay):**
  - بضغطة واحدة (`Ctrl+M`) ميرا بتتحول لشريط ترجمة مصغّر مثبّت فوق ديسكورد أو الألعاب وتقدر تسحبه لأي مكان في الشاشة.
- **🛡️ استقرار عالي ومراقب تلقائي (Watchdog):**
  - إنعاش تلقائي سريع لو محرك جوجل هنّج أو النت فصل لحظة، مع **إنقاذ تلقائي للنص المبدئي** عشان ولا جملة تضيع.
  - يعمل مع **Google Chrome** أو **Microsoft Edge** (إصدار 135+) تلقائيًا.
- **🔍 أدوات قراءة وتصدير احترافية:**
  - **بحث فوري** جوه سجل الكلام (`Ctrl+F`).
  - تصدير النص بصيغ **`.txt` عادي**، **`.txt` بالتوقيت**، أو ملف ترجمة **`.srt`**.
  - كليك يمين على أي سطر لنسخه فورًا + حفظ تلقائي لكل إعداداتك بين الجلسات.

---

## 🧠 محركات الكتابة

| المحرك | التكلفة | الإنترنت | اللهجات / اللغات | الميزة الأساسية |
| :--- | :---: | :---: | :--- | :--- |
| **جوجل عبر Chrome / Edge** ⭐ | **مجاني 100%** | مطلوب | مصري · فصحى/سعودي · English | أعلى دقة مجانية من غير حساب أو فيزا + Watchdog ضد التجميد |
| **ميرا المحلي (Moonshine)** | **مجاني 100%** | **لا يحتاج** | عربي | خصوصية كاملة وأوفلاين 100% على جهازك |
| **Microsoft Azure Speech** | باقة مجانية F0 (5 ساعات/شهر) | مطلوب | مصري · فصحى/سعودي · English | خيار سحابي إضافي بمفتاح Azure الخاص بك |

---

## ⚡ التشغيل السريع (3 خطوات)

1. حمّل ملف **`Mira-2.0.0-Windows-x64.zip`** من صفحة **[Releases](https://github.com/AboElsid/mira-desktop/releases/latest)** وفكّ الضغط كاملًا في مجلد واحد.
2. شغّل **`Mira.exe`** واختار مصدر الصوت (**ديسكورد** أو **صوت الجهاز كله** أو **الميكروفون**).
3. اختار **جوجل عبر Chrome** (أو **ميرا المحلي**) واضغط **ابدأي الكتابة** (أو `F9`).

---

## ⌨️ اختصارات الكيبورد

| الاختصار | الوظيفة |
| :--- | :--- |
| `F9` أو `Ctrl + Shift + M` | بدء / إيقاف الكتابة |
| `Ctrl + M` | تفعيل / إلغاء وضع الشريط العائم (Overlay) |
| `Ctrl + D` | تبديل الوضع الليلي / النهاري |
| `Ctrl + F` | البحث داخل الكلام المكتوب |
| `Ctrl + +` / `Ctrl + -` | تكبير / تصغير حجم الخط |

</div>

---

## 🛠️ Build from Source

Mira Desktop is built with **C# / WPF on .NET 8** for Windows 11 x64.

- **Audio Capture:** WASAPI Process Loopback (Discord process tree), WASAPI System Render Loopback, and default Windows Microphone capture.
- **Speech Engines:** On-device Moonshine ONNX runtime, headless Chrome/Edge Web Speech WebSocket bridge (with auto-recovery watchdog & draft rescue), and Azure Cognitive Services Speech SDK.

### Prerequisites
- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build & Publish
```powershell
# 1. Fetch native Moonshine / ONNX runtime libraries
powershell -ExecutionPolicy Bypass -File fetch-runtime.ps1

# 2. Build self-contained single-file Windows x64 executable
dotnet publish Mira.Desktop.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None -p:DebugSymbols=false -o dist\Mira-Windows-x64
```

### Run Automated Verification
```powershell
dotnet build tests\Mira.Desktop.Tests.csproj -c Release
tests\bin\Release\net8.0-windows\Mira.Desktop.Tests.exe cloud
tests\bin\Release\net8.0-windows\Mira.Desktop.Tests.exe capture
tests\bin\Release\net8.0-windows\Mira.Desktop.Tests.exe ui preview.png
```

---

<div align="center">

Made with 💚 for effortless live Arabic & English captions on Windows.

</div>
