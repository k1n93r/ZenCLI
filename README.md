# ZEN CLI

AI coding agent chạy ngay trong terminal của bạn, dùng key **ZendiKey**. Gõ `zenapi` trong thư mục dự án là có một agent đọc code, sửa file, chạy lệnh, test và sửa lỗi tự động.

## Cài đặt

**Cách 1 (khuyên dùng):** mở PowerShell và chạy:

```powershell
irm https://github.com/k1n93r/ZenCLI/releases/latest/download/install.ps1 | iex
```

**Cách 2:** [tải zenapi.exe](https://github.com/k1n93r/ZenCLI/releases/latest/download/zenapi.exe) rồi mở file. Ứng dụng tự cài vào `%LocalAppData%\Programs\ZenCLI` và thêm vào PATH.

Lần đầu chạy ZEN CLI sẽ tự tải **ZEN Engine** (~66 MB), các lần sau mở tức thì.

## Sử dụng

```text
cd D:\du-an-cua-ban
zenapi
```

- Nếu bạn đã cài key qua **ZendiKey Setup**, ZEN CLI tự đồng bộ key ngay lập tức.
- Nếu chưa, dán **mã ZEN (`ZEN-XXX-XXX-XXX`)** hoặc **API key (`sk-...`)** là chạy.

### Phím & lệnh trong giao diện TUI

| Phím / lệnh | Tác dụng |
|---|---|
| `/models` | chọn model của gói |
| `Tab` | đổi chế độ **Build** (sửa code) / **Plan** (chỉ đọc, lên kế hoạch) |
| `/new` | tạo phiên làm việc mới |
| `/sessions` | mở lại phiên cũ |
| `/undo`, `/redo` | hoàn tác / làm lại thay đổi |
| `@file` | đính kèm file vào câu hỏi |
| `!lệnh` | chạy lệnh shell trực tiếp |
| `/help` | xem toàn bộ lệnh trong TUI |

### Lệnh ngoài terminal

```text
zenapi login [mã|key]   đăng nhập bằng mã ZEN, key hoặc link zendikey://
zenapi status           xem gói, thanh quota, hạn dùng, model mặc định
zenapi models           xem danh sách model theo nhóm của gói
zenapi model [tên]      chọn / đổi model mặc định nhanh
zenapi doctor           tự chẩn đoán kết nối, key, engine và PATH
zenapi -c               tiếp tục phiên gần nhất
zenapi run "..."        chạy một yêu cầu không cần giao diện TUI
zenapi update           cập nhật ZEN CLI
zenapi logout           xoá key đã lưu
zenapi uninstall        gỡ ZEN CLI
```

## Tính năng

- Agent coding đầy đủ: đọc/ghi/sửa file có diff màu, tìm kiếm code, chạy lệnh, sub-agent, chế độ Plan/Build, MCP, lưu/tiếp tục phiên, tự nén ngữ cảnh khi hội thoại dài.
- Định tuyến thông minh theo gói: GPT qua Responses API, Claude / Gemini và các model khác qua API tối ưu của ZendiKey Gateway.
- Tích hợp sẵn skill `frontend-design` và `project-context`, đồng thời đọc `AGENTS.md`, `CLAUDE.md`, `.claude/skills`.
- Key lưu mã hoá bằng **Windows DPAPI**, không ghi key thô ra file cấu hình.
- Nếu Windows hiện SmartScreen khi chạy lần đầu, chọn **More info** rồi **Run anyway**.
