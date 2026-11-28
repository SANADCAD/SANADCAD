# Security Policy — SANAD CAD · سياسة الأمان

## Reporting a Vulnerability · الإبلاغ عن ثغرة أمنية
Please **do not** open a public GitHub issue for security vulnerabilities. Report them privately via **[GitHub Security Advisories](https://github.com/SANADCAD/SANADCAD/security/advisories/new)** or email **`sanadcad@gmail.com`**.

يُرجى **عدم** فتح Issue عام لأي ثغرة أمنية؛ بل الإبلاغ عنها بشكل خاص عبر **GitHub Security Advisories** أو البريد الرسمي **`sanadcad@gmail.com`**.

## Built-In Security Controls · ضوابط الأمان المدمجة
- **Path Traversal Protection:** `SecurityAndStability.SanitizeSafePath` blocks `..` escapes and untrusted roots on `XREF` and AI Bridge file operations. *(منع الخروج من المسار الموثوق).*
- **XXE Protection:** XML readers use `DtdProcessing.Prohibit` and `XmlResolver = null`. *(حماية قارئات XML).*
- **Atomic File Writes:** Project saves and session files replace atomically via temporary files. *(حفظ ذري يمنع تلف المشاريع).*
- **Geometry Sanitization:** `SecurityAndStability.SanitizeModelGeometry` repairs `NaN`/`Infinity` coordinates. *(تنقية الإحداثيات غير الصالحة).*
- **Local AI Bridge (`127.0.0.1:18765`):** Bound strictly to loopback (`127.0.0.1`), with mandatory `X-CadSketch-Token` authentication (`CADSKETCH_API_TOKEN` or CSPRNG session token) for sensitive file/project operations (`SAVE`, `EXPORT`, `XREF`, `FLOORPLAN`, `SHEET`, `RENDER path=`). *(ربط محلي فقط مع مصادقة إلزامية للعمليات الحساسة).*
