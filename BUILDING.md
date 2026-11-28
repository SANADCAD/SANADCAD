# Developer Build & Run Guide — SANAD CAD · دليل البناء للمطورين

## English
### Prerequisites
- Windows 10 or Windows 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`8.0.x`)
- Windows `d3dcompiler_47.dll` (included in Windows) and a Direct3D 11-capable GPU

### Clean-Clone Build
```powershell
git lfs install
git clone https://github.com/SANADCAD/SANADCAD.git
cd SANADCAD
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```
This compiles all 13 HLSL shaders (`vs_4_0`, `ps_4_0`, `cs_5_0`) and publishes `SANADCAD.exe` in the repository root.

### Running Automated Verification
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe
```

---

## العربية — دليل البناء والتشغيل
### المتطلبات
- نظام **Windows 10/11 (64-bit)** وحزمة **.NET 8 SDK** وكرت شاشة يدعم **Direct3D 11**.
### خطوات البناء من نسخة نظيفة
1. ثبّت `Git LFS` ثم استنسخ المستودع (`git clone https://github.com/SANADCAD/SANADCAD.git`).
2. شغّل `.\build.ps1` لبناء الملف التنفيذي الوحيد `SANADCAD.exe` مع ترجمة كافة الشيدرات الـ13 تلقائياً.
3. شغّل `.\verify.ps1` و`.\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe` للتحقق من سلامة جميع المحركات.

## Sample Projects for Testing · أمثلة اختبارية جاهزة
- [examples/architecture.cadsketch](./examples/architecture.cadsketch) — Basic architectural massing · كتلة معمارية
- [examples/material-studio.cadsketch](./examples/material-studio.cadsketch) — PBR material study · دراسة خامات فيزيائية
- [examples/ModernVilla_Realism.cadsketch](./examples/ModernVilla_Realism.cadsketch) — Multi-material villa · فيلا متعددة الخامات
- [pro-examples/printable-vase.cadsketch](./pro-examples/printable-vase.cadsketch) — 3D printing sample · نموذج للطباعة ثلاثية الأبعاد
