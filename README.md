<div dir="rtl">

# 📶 نتك — Netak Desktop
**مدير استهلاك الإنترنت الذكي وحماية الباقة لنظام ويندوز (Windows 10 / 11)**

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6?logo=windows)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-10B981.svg)](LICENSE)
[![Build & Test](https://github.com/JubranAbdulWahab/Netak/actions/workflows/dotnet-ci.yml/badge.svg)](https://github.com/JubranAbdulWahab/Netak/actions)

تطبيق سطح مكتب احترافي خفيف وسريع بلغة **C# (.NET 8 WPF)** لمتابعة استهلاك الإنترنت بدقة عالية، الفصل الكامل بين الشبكات (مثل مودم يمن فورجي وشبكات الكروت)، الاستعلام عن رصيد **يمن فورجي** من داخل التطبيق، وحماية باقتك من تحديثات ويندوز والبرامج الشرهة في الخلفية.

---

## ✨ أبرز المميزات

* **📡 فصل ذكي بين الشبكات:** يكتشف شبكة الواي فاي المتصلة تلقائياً (مثل `Jub` و `الاسطوره` أو أي شبكة أخرى) ويحسب استهلاك كل شبكة بشكل منفصل تماماً بدون أي تداخل.
* **🎯 متابعة الباقات + الوضع الحر:** أضف باقتك الحالية (15 غيغا، 25 غيغا، إلخ) لمتابعة المتبقي عبر عداد دائري متوهج وتوقع ذكي لعدد الأيام المتبقية. وحتى بدون إضافة باقة، يحسب التطبيق استهلاكك (اليوم / الأسبوع / الشهر / الإجمالي) تلقائياً.
* **🌐 استعلام رصيد يمن فورجي بضغطة زر:** نافذة مدمجة تفتح البوابة الرسمية (`ptc.gov.ye/4g`)، تحفظ رقم اشتراكك وتعبّئه تلقائياً بالأرقام الإنجليزية، مع إمكانية مزامنة الرصيد الرسمي مع عداد نتك.
* **🛡️ حماية الباقة وإيقاف التحديثات:** إيقاف خدمات **Windows Update** و **Delivery Optimization** وتفعيل الاتصال المحدود (**Metered Connection**) بضغطة زر.
* **🚫 جدار حماية للتطبيقات (App Blocker):** قطع الإنترنت عن أي برنامج شغّال أو أي ملف `.exe` عبر جدار حماية ويندوز وإعادته متى شئت.
* **💾 ذاكرة دائمة وأرشيف شامل:** قاعدة بيانات **SQLite (WAL Mode)** تحفظ سجل الاستهلاك وأرشيف الباقات السابقة بشكل دائم ومقاوم لانقطاع الكهرباء.

---

## 🏗️ معمارية المشروع (Architecture)

```text
Netak/
├── Netak.Core/        # منطق الحسابات، قاعدة بيانات SQLite، ومحرك تتبع الشبكات
├── Netak.Desktop/     # واجهة المستخدم WPF، خدمة جدار الحماية، وبوابة يمن فورجي
├── Netak.Tests/       # اختبارات برمجية آلية (xUnit) لضمان دقة الحسابات وعزل الشبكات
└── .github/workflows/ # أتمتة الاختبار وبناء ملف Netak.exe تلقائياً عبر GitHub Actions
```

---

## 🚀 التشغيل وبناء ملف `Netak.exe` المستقل

### المتطلبات
* Windows 10 أو Windows 11 (x64)
* [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (للبناء فقط — ملف `Netak.exe` الناتج يعمل على أي جهاز بدون تثبيت أي أدوات)

### خطوات البناء بضغطة واحدة
1. قم بتحميل المستودع أو استنساخه:
   ```bash
   git clone https://github.com/JubranAbdulWahab/Netak.git
   cd Netak
   ```
2. شغّل الملف **`Build-Netak-EXE.bat`** (سيقوم بتشغيل الاختبارات الآلية أولاً ثم إخراج ملف `Release_EXE/Netak.exe` مستقل بالكامل).

---

## 🧪 تشغيل الاختبارات البرمجية (Automated Tests)

```bash
dotnet test Netak.Tests/Netak.Tests.csproj -c Release
```

---

## 👨‍💻 المطور

**م/جبران عبدالوهاب (Jubran AbdulWahab)**  
* GitHub: [@JubranAbdulWahab](https://github.com/JubranAbdulWahab)

</div>
