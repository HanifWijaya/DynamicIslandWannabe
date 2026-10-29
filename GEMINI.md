# Dynamic Island Development Rules

## 1. Build & Compilation Policy (Strict)
- **JANGAN PERNAH menjalankan `dotnet build`, `dotnet publish`, atau perintah kompilasi/build secara otomatis.**
- Biarkan user me-run dan menguji aplikasi secara manual terlebih dahulu di lokal.
- Hanya jalankan build / publish jika user secara eksplisit meminta (misalnya: "build", "coba build", "publish").

## 2. Git Commit & Push Policy (Strict)
- **JANGAN PERNAH menjalankan `git commit` atau `git push`.**
- Git commit dan push sepenuhnya dikelola dan dieksekusi oleh user sendiri.
- Agent hanya diperbolehkan memeriksa status repositori (`git status`, `git diff`) atau memberikan rekomendasi pesan commit jika diminta, tetapi TIDAK BOLEH mengeksekusi commit maupun push ke remote repository.
