# BOM Renderer builds — 2026.12.28-r1

Hai gói đã compile từ source hiện tại trên nhánh dev:

- [Windows x86_64](win/README.md): Direct3D11 render + H264 OpenH264 software, sửa chiều video.
- [Linux x86_64](linux/README.md): AUTO NVIDIA rendering/NVENC hoặc Mesa/OpenH264 khi không có NVIDIA.

Tải ZIP tương ứng và kiểm tra SHA256SUMS. ZIP được lưu bằng Git LFS vì vượt 100 MB.
Dùng Download raw / URL media.githubusercontent.com trong từng hướng dẫn. Nếu clone repository, cài Git LFS
và chạy `git lfs pull --include="build/**"`; GitHub source-code ZIP không phải gói renderer để deploy.

K.O. mới giữ nhịp va chạm rồi slow motion có giới hạn deadline. Gameplay/BE/Socket.IO/audio và ba lớp
1080p/720p/480p giữ nguyên. Hai native FFI được dùng lại, không biên dịch lại.

Không chứa token, renderer.env, private local JSON, key SSH, log hoặc native source trong ZIP.
Chưa deploy hay restart production VPS. Trạng thái runtime trên VPS/FE: **PENDING_VM_VALIDATION**.
