# Contributing to SANAD CAD (Developer Guide)

Thank you for helping build **SANAD CAD**! All contributions are welcome under **GNU AGPL-3.0**.

## Step-by-Step Workflow (Fork → PR)
1. **Fork** the repository: click **Fork** on https://github.com/SANADCAD/SANADCAD.
2. **Clone** your fork with Git LFS:
   ```powershell
   git lfs install
   git clone https://github.com/YOUR_USERNAME/SANADCAD.git
   cd SANADCAD
   ```
3. **Build** locally (`.NET 8 SDK` on Windows 10/11):
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
   ```
4. **Create a Branch** for your task:
   ```powershell
   git checkout -b feat/issue-12-short-description
   ```
5. **Implement & Test** (never merge before review and passing tests!):
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
   powershell -NoProfile -ExecutionPolicy Bypass -File .\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe
   ```
6. **Commit** with a clear Conventional Commit message:
   ```powershell
   git add .
   git commit -m "feat(gpu): describe your change clearly"
   git push origin feat/issue-12-short-description
   ```
7. **Open a Pull Request** against `SANADCAD/SANADCAD` (`main`), referencing the Issue number (e.g., `Closes #12`).

## Mandatory Engineering Rules
- **Backward Compatibility:** Never break loading of `.cadsketch` files (`v1–v5`).
- **No Mocks or Stubs:** Every UI button or engine feature must execute real logic and pass automated verification.
- **No Unreviewed Merges:** All PRs require passing CI (`build-and-verify`) and maintainer code review.
- **Single Binary Policy:** Do not commit `*.exe`, `*.zip`, `bin/`, `obj/`, or temporary test artifacts.
- **New `.cs` Files:** Register any new `.cs` file in `<Compile Include="..." />` inside `SANADCAD.csproj`.

---

## دليل المطور الجديد (العربية)
1. اعمل **Fork** للمستودع، ثم **Clone** مع تفعيل `git lfs install`.
2. ابنِ المشروع محلياً عبر `.\build.ps1` وتأكد من اجتياز `.\verify.ps1`.
3. أنشئ فرعاً جديداً (`git checkout -b feat/...`)، ثم اكتب الكود والاختبارات، واعمل `Commit` و`Push` ثم افتح **Pull Request** للمراجعة (لا يُدمج أي تعديل قبل المراجعة واجتياز الاختبارات).
