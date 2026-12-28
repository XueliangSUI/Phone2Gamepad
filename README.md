<div align="center">
  <img src="assets/logo.png" alt="Phone2Gamepad Logo" width="112" height="112" />
  <h1>Phone2Gamepad</h1>
  <p><strong>Turn your phone into an Xbox 360 gamepad in 10 seconds — Free, Easy, and Built for Co-op.</strong></p>
  <p><em>Phone2Gamepad 只需10秒钟，让你的手机变手柄！免费，方便，好用！谁说免费的就不能是最好的？</em></p>
  <p><a href="#english">English</a> · <a href="#中文">中文</a></p>
</div>

---

<a id="english"></a>
## English

An open-source, ad-free, zero-install virtual Xbox 360 gamepad solution built for local co-op games like *It Takes Two* and *Split Fiction*.

### Quick Start (10 Seconds)
1. Install [ViGEmBus v1.22.0](https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0) (first time only, Windows 10/11).
2. Run `Phone2Gamepad.exe`. If the amber firewall banner appears, click **⚡ Allow Firewall Now**.
3. Connect phone & PC using any method below, then **scan the QR code and open it in your phone browser**:
   - Same Wi-Fi (**5GHz recommended**)
   - Phone hotspot → PC, or PC hotspot → Phone (**5GHz recommended**)
   - USB cable + **USB Tethering** (`< 1ms` latency)

> Press `Win + R` and run `joy.cpl` to verify the virtual Xbox 360 controller.

### Key Highlights
- **Native Xbox 360 Emulation (P1 ~ P4)**: True XInput via ViGEmBus, up to 4 players, with per-slot reorder (`↑`/`↓`) and kick controls.
- **Ultra-Low Latency**: 12-byte Little-Endian binary frames + auto-upgrading **WebRTC UDP DataChannel** (WebSocket fallback) — `2~6ms` on 5GHz, `< 1ms` over USB.
- **Touchscreen Ergonomics**: Floating/fixed joysticks, expanded invisible hit-zones for D-Pad & ABXY, drag-and-resize layout editor with presets, `LT/RT` toggle mode, 40ms tap-drop guard, and 500ms disconnect auto-zero watchdog.
- **Single-File & Hassle-Free**: Mobile PWA embedded in one `.exe`, automatic network change detection, system tray mode, and English/Chinese UI toggle.

### Known Platform Limitations & Workarounds

| Limitation | Root Cause | Workaround |
| :--- | :--- | :--- |
| **Cannot connect on campus/public Wi-Fi** | AP/Client isolation blocks LAN peer traffic | Use a **5GHz Hotspot** or **USB Tethering** |
| **100ms+ jitter on 2.4GHz** | 2.4GHz congestion & Bluetooth radio sharing | Switch to **5GHz** or **USB Tethering** |
| **No direct fullscreen on iOS Safari** | Apple blocks `requestFullscreen()` on iPhone | Tap Safari **Share (↑) → Add to Home Screen** |
| **No PC game rumble on iOS Safari** | iOS Safari lacks the Web Vibration API | Local tap haptics work on iOS 17.4+; full rumble on Android Chrome |
| **No vibration on some Android browsers** | Non-Chrome browsers may block HTTP vibration | Use **Chrome** and enable system touch vibration |

### Build from Source (.NET 8 SDK)
```powershell
dotnet test Phone2Gamepad.sln
dotnet publish src\Phone2Gamepad\Phone2Gamepad.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish\win-x64
```

### License
Released under the [MIT License](LICENSE) — free for personal and commercial use, provided the original copyright and attribution notice are preserved.

---

<a id="中文"></a>
## 中文

零广告、免装手机 App、扫码即连的开源虚拟 Xbox 360 手柄方案，专为《双人成行》《双影奇境》等本地双人/多人游戏打造。

### 快速开始（10 秒上手）
1. 安装虚拟手柄驱动 [ViGEmBus v1.22.0](https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0)（仅首次需要）。
2. 运行 `Phone2Gamepad.exe`；若顶部出现黄色防火墙提示，点击 **⚡ 立即放行防火墙**。
3. 手机与电脑通过以下任一方式互联，**扫码并在浏览器中打开即连**：
   - 同一 Wi-Fi（**推荐 5GHz**）
   - 手机开热点给电脑连，或电脑开热点给手机连（**推荐 5GHz**）
   - 数据线直连并开启 **USB 网络共享**（延迟 `< 1ms`）

> 按 `Win + R` 运行 `joy.cpl` 可实时验证虚拟手柄响应。

### 核心优势与功能
- **原生 Xbox 360 手柄（P1 ~ P4）**：底层模拟标准 XInput，游戏原生识别；支持最多 4 人同屏、槽位上下调整（`↑`/`↓`）与踢出。
- **极低延迟传输**：12 字节极简二进制帧 + **WebRTC UDP DataChannel**（自动升级，WebSocket 兜底），5GHz 实测 `2~6ms`，USB `< 1ms`。
- **触屏体验打磨**：浮动/固定摇杆、十字键与 ABXY 隐形扩大热区、可视化拖拽布局编辑器与多预设、`LT/RT` 扳机锁定切换、PC 端 40ms 轻点防漏、500ms 断连自动归零。
- **零门槛轻量交付**：所有前端内嵌于单个 `.exe`，支持网络变化自动刷新二维码、系统托盘驻留、中英文一键切换。

### 已知限制与解决方案

| 限制现象 | 原因（平台/网络层限制） | 推荐方案 |
| :--- | :--- | :--- |
| **校园网/公共 Wi-Fi 连不上** | 路由器开启 AP 隔离拦截内网互访 | 改用 **5GHz 热点** 或 **USB 网络共享** |
| **2.4GHz 延迟偶发 100ms+** | 2.4GHz 信道拥挤 + 蓝牙共存干扰 | 切换 **5GHz 频段** 或 **USB 网络共享** |
| **iOS Safari 无法一键全屏** | Apple 禁用网页 `requestFullscreen()` | 点 Safari **分享 (↑) → 添加到主屏幕** 打开 |
| **iOS 无游戏持续震动回传** | iOS Safari 未开放 `navigator.vibrate()` | iOS 17.4+ 支持按键本地轻触感；完整震动用 Android Chrome |
| **部分国产安卓浏览器无震动** | 浏览器屏蔽非 HTTPS 震动 API | 建议使用 **Chrome** 并开启系统触摸振动 |

### 从源码构建（.NET 8 SDK）
```powershell
dotnet test Phone2Gamepad.sln
dotnet publish src\Phone2Gamepad\Phone2Gamepad.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish\win-x64
```

### 开源协议
本项目基于 [MIT License](LICENSE) 开源 —— 允许免费使用、修改与商用，但须保留原作者版权与来源声明。
