# Dynamic Island Development Rules

## 1. Build & Compilation Policy (Strict)
- **JANGAN PERNAH menjalankan `dotnet build`, `dotnet publish`, atau perintah kompilasi/build secara otomatis.**
- Biarkan user me-run dan menguji aplikasi secara manual terlebih dahulu di lokal.
- Hanya jalankan build / publish jika user secara eksplisit meminta (misalnya: "build", "coba build", "publish").

## 2. Single File Publish / .EXE Output Directory Policy (Strict & Wajib)
- **Lokasi Output WAJIB**: Setiap kali user meminta untuk melakukan publish / build single file executable (`.exe`), output file **WAJIB** diarahkan langsung ke folder root publish:
  `E:\Project\test-dynamicisland\publish`
- **DILARANG KERAS**: Menaruh atau membiarkan output single file publish berada di folder default bin dalam subdirektori `src`, seperti:
  `src/.../bin/.../publish`
- **Aturan Eksekusi Perintah Publish**:
  - Selalu sertakan argumen output eksplisit: `-o E:\Project\test-dynamicisland\publish` (atau `-o publish` jika dijalankan dari root repositori).
  - Contoh perintah yang benar:
    ```powershell
    dotnet publish src/DynamicIsland.App -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true -o E:\Project\test-dynamicisland\publish
    ```
  - Setelah publish selesai, pastikan file `.exe` dan aset pendukungnya benar-benar ada di `E:\Project\test-dynamicisland\publish`.

## 3. Git Commit & Push Policy (Strict)
- **JANGAN PERNAH menjalankan `git commit` atau `git push`.**
- Git commit dan push sepenuhnya dikelola dan dieksekusi oleh user sendiri.
- Agent hanya diperbolehkan memeriksa status repositori (`git status`, `git diff`) atau memberikan rekomendasi pesan commit jika diminta, tetapi TIDAK BOLEH mengeksekusi commit maupun push ke remote repository.

## 4. Autonomous Execution Policy ("Gasin Aja")
- **Bias for Action (Langsung Gas Kode)**: Langsung buat file baru, edit, dan refactor kode tanpa perlu banyak bertanya atau menunggu konfirmasi untuk hal-hal teknis implementasi.
- **Proaktif Run Command**: Di luar perintah build (`dotnet build`/`publish`) dan Git (`commit`/`push`), bebas dan proaktif jalankan terminal command yang dibutuhkan (inspeksi file, analisa direktori, cek proses, diagnosa, dsb.) secara otomatis untuk menyelesaikan task secepat mungkin.
- **Mandiri & Solutif**: Eksekusi perbaikan dan fitur langsung end-to-end sampai selesai di level kode.
