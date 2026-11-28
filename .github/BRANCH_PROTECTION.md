# Branch Protection Recommendations (`main`)

Before making the SANAD CAD repository public, configure the following rules in **GitHub Repository Settings → Branches → Add branch protection rule (`main`)**:

1. **Require a pull request before merging**
   - Require approvals: `1` (minimum)
   - Dismiss stale pull request approvals when new commits are pushed
   - Require review from Code Owners (`.github/CODEOWNERS`)
2. **Require status checks to pass before merging**
   - Require branches to be up to date before merging
   - Required check: `build-and-verify` (`.github/workflows/ci-build-test.yml`)
3. **Require signed commits** (recommended for maintainers)
4. **Do not allow bypassing the above settings**
5. **Restrict force pushes and deletions** on `main`
