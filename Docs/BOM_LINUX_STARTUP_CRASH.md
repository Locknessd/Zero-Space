# Linux startup crash — phân tích 2026-11-12

## Kết luận từ trace do người dùng cung cấp

Unity 6000.4.0f1, Linux x86_64, Mono; container Vast.ai Ubuntu 24.04, RTX 3060, X11 `:20`.
Lỗi trực tiếp là dereference con trỏ NULL trong đường SDL khởi tạo Fcitx IME/D-Bus.
Người dùng đã xác nhận chạy lại trên Vast.ai: vượt SIGSEGV, khởi tạo OpenGL 4.5 và Socket.IO Connected.
Lỗi NullReferenceException ở teardown/LiveKit sau đó được phân tích riêng trong
[BOM_LIVEKIT_CONNECT_DIAGNOSTICS.md](BOM_LIVEKIT_CONNECT_DIAGNOSTICS.md).

Ở lần chạy GDB đã cung cấp:

- UnityPlayer load base: `0x756b3e692000` (segment đầu, offset file 0).
- RIP: `0x756b40cf215c`; ELF virtual address tương đối: `0x266015c`.
- Đối chiếu `UnityPlayer_s.debug` của Linux Mono nondevelopment 6000.4.0f1:

| Frame | Offset ELF | Symbol |
|---|---|---|
| 0 | `0x266015c` | `SDL_Fcitx_Init + 0xb9` |
| 1 | `0x264ade0` | `SDL_IME_Init + 0x4a` |
| 2 | `0x2654b7d` | `X11_VideoInit + 0x154c` |
| 3 | `0x260f25b` | `SDL_InitSubSystem + 0x566` |
| 4 | `0x22424bc` | `PlayerMain + 0x5c7c` |

Lệnh lỗi `cmpq $0,(%rbx)` với `rbx=0` khớp byte máy ở file offset `0x265f15c` của engine cài sẵn.
Các chuỗi ở địa chỉ RIP-relative cũng khớp:
`org.freedesktop.portal.Fcitx`, `/org/freedesktop/portal/inputmethod`,
`org.fcitx.Fcitx.InputMethod1`, `CreateInputContext`.
Đây là chứng cứ symbol/disassembly của nhánh IME, không suy luận chỉ từ dòng Keyboard Layout.

Danh sách shared libraries tại crash chưa có Mono, LiveKit hay NVIDIA/OpenGL driver.
Lỗi importer LiveKit tìm thấy bên dưới là lỗi cấu hình riêng, không phải bằng chứng gây ra crash IME này.
Strace đã gửi là danh sách có lọc `openat/access/connect`, không đủ để gọi dòng cuối là syscall cuối tuyệt đối.
Các lần thiếu `.Xauthority`/`.XCompose` riêng lẻ không chứng minh lỗi quyền X11; trace vẫn kết nối X20 thành công.

## Workaround áp dụng

Renderer không nhận text từ người dùng, nên launcher đặt sau khi đọc `renderer.env`:

```bash
export SDL_IM_MODULE=none
export XMODIFIERS='@im=none'
```

`run-renderer.sh` mặc định áp dụng với `BOM_RENDERER_DISABLE_IME=1`, cho phép opt-out bằng giá trị `0`.
Có thể cập nhật riêng launcher trên VPS để thử; thay đổi plugin importer cần build/upload lại player.
Với launcher cũ, có thể thử trước khi rebuild:

```bash
cd /workspace/bom-renderer
SDL_IM_MODULE=none XMODIFIERS=@im=none bash ./run-renderer.sh
```

Nếu `renderer.env` gán lại các biến IME, bỏ các dòng đó hoặc cập nhật launcher mới.
Không sửa binary UnityPlayer.so. Không tắt graphics/camera để chữa lỗi này.
Workaround đi qua nhánh Fcitx; nguyên nhân sâu hơn khiến D-Bus context NULL cần thêm trace loader/session bus.
Không kết luận thiếu gói cụ thể chỉ từ `ldd` của executable và UnityPlayer.so:
SDL nạp D-Bus động nên `ldd` không bao phủ đường đó.

Tham chiếu mã nguồn SDL chính thức:
[chọn backend IME](https://github.com/libsdl-org/SDL/blob/SDL2/src/core/linux/SDL_ime.c),
[Fcitx và CreateInputContext](https://github.com/libsdl-org/SDL/blob/SDL2/src/core/linux/SDL_fcitx.c),
[D-Bus nạp động](https://github.com/libsdl-org/SDL/blob/SDL2/src/core/linux/SDL_dbus.c).
Mã SDL hiện tại có guard NULL; không coi mã upstream hiện tại là bản byte-for-byte của SDL nhúng trong Unity.

## Rà soát project

| Mục | Kết quả |
|---|---|
| Unity | 6000.4.0f1, revision 8cf496087c8f |
| Target | StandaloneLinux64; menu build chọn rõ Player subtarget |
| Backend | Standalone: Mono (`scriptingBackend: 0`) |
| Graphics APIs | Linux dùng automatic; OpenGL test riêng không chứng minh game chạy OpenGL |
| Graphics Jobs | Linux tắt |
| Window | Project FullScreenWindow; launcher ghi đè windowed 1280×960 |
| Input | Legacy Input; lỗi xảy ra trong khởi tạo SDL native |
| Preloaded assets | Rỗng |
| WebGL imports | `__Internal` được guard bằng UNITY_WEBGL && !UNITY_EDITOR |
| LiveKit SDK | 2.1.1; FFI v0.13.2 |
| FFI startup | SDK có SubsystemRegistration; không cần chờ publisher.Start mới gọi native |

Đã sửa importer: DLL Windows x86_64 không còn được bật/preload ở Linux hoặc macOS;
SO Linux chỉ dùng Linux x86_64, không dùng Windows/macOS. GUID và binary giữ nguyên.
Managed DLL là PE/AnyCPU hợp lệ trên Mono, không vô hiệu hóa chúng vì đuôi `.dll`.
Build guard chỉ kiểm tra plugin native, từ chối binary không phải ELF x86_64 hoặc CPU sai.

Output build mới có audit API/backend/plugin/preload và SHA256 UnityPlayer.so, không có credential.
Chỉ chép symbol từ variation phù hợp khi SHA256 engine output khớp module nguồn.
Các marker `[BOM Linux startup]` đánh dấu giai đoạn managed. Thứ tự giữa các callback cùng loại không bảo đảm,
nên thiếu marker đầu không tự chứng minh chưa chạy bất kỳ mã managed nào.

## Thu log nếu còn lỗi

Chạy đúng user, DISPLAY và XAUTHORITY như lúc crash; không thêm sudo trước gdb/strace một cách mặc định.
Không dùng systemctl trong container có PID 1 khác systemd.
Script chỉ chạy một instance qua cùng renderer.lock và không ghi buffer đọc/ghi credential vào strace.

```bash
cd /workspace/bom-renderer
bash ./debug-linux-startup.sh . inspect
BOM_RENDERER_DISABLE_IME=0 bash ./debug-linux-startup.sh . gdb
BOM_RENDERER_DISABLE_IME=1 bash ./debug-linux-startup.sh . gdb
```

Nếu `renderer.env` chứa BOM_RENDERER_DISABLE_IME thì sửa giá trị trong file đó cho từng lần thử.
Mode trace: `bash ./debug-linux-startup.sh . trace`.
Output riêng mỗi lần trong `logs/startup-...`: environment.txt, Player.log, gdb.txt hoặc trace.TID/fault-context.txt.
GDB dừng tại SIGSEGV trước crash handler và ghi symbols, mappings, registers, instructions, backtrace mọi thread.
Hai file debug phải khớp đúng engine build; không trộn symbol Development với Release.

## Kiểm tra local

- C# runtime/Editor compile với references Unity thật.
- Unity Editor đã chạy native plugin audit thành công: 2 ELF x86_64 hợp lệ, gồm AppUI native (preload)
  và LiveKit FFI Linux (load on demand); DLL Windows bị loại khỏi Linux.
- Bash syntax check cho launcher và collector.
- `Tools/BomRenderer/Tests/LauncherImeChecks.sh`: executable giả offline xác minh default disable,
  explicit disable và opt-out IME; không mở socket hoặc kết nối LiveKit.
- Việc chạy game/render/publish trên container của người dùng cần kiểm tra lại ở VPS.
