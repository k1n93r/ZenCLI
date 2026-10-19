# ZEN CLI

AI coding agent chạy trong terminal, dùng key **zendigikey.shop**. Gõ `zenapi` trong thư mục dự án là có một agent đọc code, sửa file, chạy lệnh, test và sửa lỗi cho bạn, giống Codex CLI / Claude Code.

## Cài đặt

**Cách 1:** mở PowerShell và chạy:

```powershell
irm https://github.com/k1n93r/ZenCLI/releases/latest/download/install.ps1 | iex
```

**Cách 2:** [tải zenapi.exe](https://github.com/k1n93r/ZenCLI/releases/latest/download/zenapi.exe) rồi mở file. Nó tự cài vào `%LocalAppData%\Programs\ZenCLI` và thêm vào PATH.

Lần đầu ZEN CLI tải engine (khoảng 60 MB), những lần sau mở ngay.

## Sử dụng

```
cd D:\du-an-cua-ban
zenapi
```

Lần đầu nó hỏi **mã ZEN (ZEN-XXX-XXX-XXX) hoặc API key (sk-...)**. Dán vào là xong, những lần sau vào thẳng.

Trong giao diện:

| Phím / lệnh | Tác dụng |
|---|---|
| `/models` | chọn model của gói |
| `Tab` | đổi chế độ **Build** (sửa code) / **Plan** (chỉ đọc, lên kế hoạch) |
| `/new` | phiên mới |
| `/sessions` | mở lại phiên cũ |
| `/undo`, `/redo` | hoàn tác thay đổi |
| `@file` | đính kèm file vào câu hỏi |
| `!lệnh` | chạy lệnh shell |
| `/help` | xem tất cả lệnh |

Lệnh ngoài:

```
zenapi login [mã|key]   đăng nhập bằng mã/key mới
zenapi status           xem gói, số dư, hạn dùng
zenapi models           xem model của gói
zenapi -c               tiếp tục phiên gần nhất
zenapi run "..."        chạy một yêu cầu không cần giao diện
zenapi update           cập nhật
zenapi logout           xoá key đã lưu
zenapi uninstall        gỡ ZEN CLI
```

## Có gì bên trong

- Agent đầy đủ: đọc/ghi/sửa file có diff, chạy lệnh, tìm kiếm code, sub-agent, chế độ Plan, MCP, lưu và tiếp tục phiên, tự nén ngữ cảnh khi hội thoại dài.
- Model theo gói: GPT đi qua Responses API giống Codex, Gemini và các model khác qua Chat Completions.
- Skill có sẵn: `frontend-design` (thiết kế giao diện đẹp, responsive, đúng chuẩn accessibility) và `project-context` (đọc hiểu dự án trước khi sửa). Agent tự nạp khi cần.
- Đọc hướng dẫn của dự án: `AGENTS.md`, `CLAUDE.md`, skill trong `.claude/skills` và `.opencode/skills`.
- Key lưu mã hoá bằng Windows DPAPI, không ghi ra file cấu hình. ZEN CLI chỉ nói chuyện với zendigikey.shop.

## Ghi chú

- Engine là [OpenCode](https://github.com/anomalyco/opencode) (MIT), ZEN CLI cấu hình riêng và tách biệt hoàn toàn với OpenCode bạn tự cài (nếu có).
- Dữ liệu: `%LocalAppData%\ZenCLI` (cấu hình, phiên, cache).
- Nếu Windows hiện cảnh báo SmartScreen, chọn **More info** rồi **Run anyway**.
