# LanShareSharp（LSS）

Windows 下的局域网高速文件共享服务：**WPF 管理端 + 跨平台 Core（内嵌 Kestrel）+ 跨平台 CLI**，单进程即可同时运行多个共享。一个端口绑定一个文件夹，启动后局域网内任何设备用浏览器打开即可浏览、上传、下载，类似轻量版 IIS 文件服务。

> 架构已拆分为 `LanShareSharp.Core`（`net8.0`，无任何 WPF/WinForms 依赖）、`LanShareSharp.Cli`（`net8.0`，Windows / Linux / 树莓派通用）与 `LanShareSharp`（WPF 管理端，Windows 专用）。后续部署树莓派时直接使用 CLI + 同一份 JSON 配置即可。

## 功能

- **多共享配置**：每个共享独立配置名称、端口、根目录、是否允许写入、是否随应用自动启动；配置自动保存到 `%AppData%\LanShareSharp\shares.json`。
- **桌面端界面**：深色无边框布局——自定义 `WindowChrome` 标题栏（应用图标、版本号、拖动/双击最大化、**最小化 / 最大化·还原 / 关闭** 的 Path 描边图标）、左侧共享列表、可拖动分隔条、右侧“共享设置 / 使用说明 / 偏好设置”标签页、底部状态栏。
- **页内图片/视频查看器（重点优化）**：
  - 点击图片、视频文件名或“预览”不再跳转新标签页，而是在当前页面的全屏查看器中打开；**左上角“返回”/“关闭”/手机系统返回键都能直接回到文件列表**，不再出现手机 Edge 单独打开 MP4 后无法返回的问题。
  - 查看器内可切换上一项/下一项（桌面方向键、手机左右滑动、底部/两侧按钮），顶部显示文件名与 `序号 / 总数`。
  - 视频使用 `<video controls playsinline>` + HTTP Range 流式播放，图片/音频/PDF/文本同样支持；右上角可随时下载当前文件。
  - 实现方式：打开查看器时 `history.pushState` 压入一条同 URL 历史记录，返回时触发 `popstate` 只关闭查看器而不离开当前目录。
- **浏览器目录浏览**：面包屑导航、当前目录筛选、按名称/大小/修改时间排序、多选操作；支持只读共享。
- **多文件并发上传**：默认 4 路并发，支持拖拽多个文件、逐文件进度/速度、取消、失败提示；同名文件默认自动重命名（`name (1).ext`），也可勾选覆盖；全部成功后传输队列自动折叠。
- **全速下载**：文件直传支持 `Range`（断点续传、视频拖动）；文件夹或选中多项通过流式 ZIP 打包下载，ZIP 采用存储模式（不压缩），避免压缩占用 CPU。
- **托盘与开机启动（WPF）**：
  - 系统托盘图标常驻：左键/双击恢复主窗口，右键菜单可“显示主窗口 / 启动全部共享 / 停止全部共享 / 退出 LanShareSharp”。
  - “偏好设置”页可开关 **开机自动启动**（写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，命令附带 `--minimized`，无需管理员权限）与 **关闭窗口时最小化到托盘**（默认开启）。开启后点击关闭按钮只隐藏窗口、共享继续运行；只有托盘菜单“退出”才会停止全部监听并退出进程。
  - 偏好保存在配置目录的 `ui-settings.json`。
- **单实例唤醒**：重复双击 `LanShareSharp.exe` / 快捷方式（或再次 `dotnet run`）时不会启动第二个实例，新进程会通知已运行实例把主窗口从托盘/最小化状态恢复并激活到前台，然后自动退出；已启动的共享服务不受影响。
- **阿里云域名解析同步（DDNS）**：WPF 管理端设有独立的 **DDNS 同步** 标签页，可填写阿里云 AccessKey、主域名（如 `doer.ltd`）与主机记录（默认 `lss`，也可填 `www`、`@`、`download` 等），选择 **解析为外网 IP（默认，保持现状）或内网 IP（仅局域网访问）**；支持读取 A 记录、立即同步、每 5 分钟自动同步与状态提示。公网 IP 变化时自动更新已有 A 记录，不存在则新建（新建时自动写入备注 `From LanShareSharp`）；内网模式使用本机选定的局域网 IPv4 解析，不请求公网 IP 服务。AccessKey Secret 使用 Windows DPAPI 加密后保存在本机 `ui-settings.json`。
- **CLI（跨平台 / 树莓派）**：`LanShareSharp.Cli --config shares.json` 按同一份 JSON 配置启动共享；支持 `--check` 只校验配置、`--help`、`--version`；收到 Ctrl+C / SIGTERM 时优雅停止全部共享。
- **安全防护**：拒绝 `..` 穿越、盘符/UNC、ADS 冒号、Windows 保留名、非法字符；拒绝访问/删除符号链接与目录联接；路径校验策略在 Windows / Linux 保持一致；HTML/SVG 等不会以可执行页面形式在线渲染。

## 运行环境

- **WPF 管理端**：Windows 10 / 11 x64，.NET 8 SDK（构建）/ .NET 8 Desktop Runtime + ASP.NET Core Runtime（运行）；或使用自包含单文件发布。
- **CLI / Core**：Windows / Linux（x64、arm64、arm 32 位）/ macOS，.NET 8 Runtime 或自包含发布；树莓派 64 位系统使用 `linux-arm64`，32 位系统（armhf）使用 `linux-arm`。

## 快速开始（Windows WPF）

```powershell
# 在仓库根目录执行
dotnet run --project src/LanShareSharp -c Release
```

或运行构建产物：

```text
src\LanShareSharp\bin\Release\net8.0-windows\LanShareSharp.exe
```

首次启动会自动创建一个默认共享（端口 `8080`，根目录为当前用户的“下载”文件夹，若端口被占用会自动选一个空闲端口）并立即启动。窗口右侧会显示局域网访问地址，把地址发给同一局域网内的电脑或手机即可访问。

> 首次监听端口时 Windows 防火墙可能弹出提示，请勾选“专用网络”并允许访问；若误点了取消，可手动放行 `LanShareSharp.exe` 或对应 TCP 端口。

### 手机查看图片 / 视频

1. 在共享设置中把根目录设为图片或视频所在文件夹，启动共享。
2. 手机浏览器打开局域网地址，进入文件夹。
3. 点击图片或视频文件名（或“预览”），进入页内查看器；视频直接播放（Range 流式，不整段下载）。
4. 点左上角 **返回** 或手机系统返回键回到列表；也可以点底部左右按钮切换上一个/下一个，或直接左右滑动（图片/文本）。

## 使用说明（WPF 管理端）

1. 左侧列表点击 **+ 新建共享**，填写名称、端口，选择根目录。
2. 按需开关“允许写入（上传、新建文件夹、删除）”和“应用启动时自动启动此共享”。
3. 点击 **启动共享**；若修改了正在运行的共享的端口、目录、名称或写入权限，点击 **保存并应用** 会自动重启使其生效。
4. “偏好设置”页可设置开机启动、关闭窗口最小化到托盘，以及查看/打开配置文件所在目录。
5. 浏览器端：
   - 点击文件夹名或“打开”进入；点击图片/视频/文本等可预览文件名进入页内查看器，点击“下载”始终下载原文件（文件夹打包为 ZIP）。
   - “上传文件”或直接把多个文件拖入页面，右下角传输队列显示并发进度与速度。
   - 勾选多项后可“打包下载”或“删除所选”；支持 `/` 快捷键聚焦筛选框、`Esc` 关闭查看器或弹窗、方向键切换查看器项目。

## 阿里云域名解析同步（DDNS）

WPF 管理端 **DDNS 同步** 标签页（已从“偏好设置”独立为单独页面）：

1. 在“偏好设置 → 解析地址类型”中选择：
   - **不勾选“解析为内网 IP”**：使用公网 IP 解析（默认，保持现状），自动获取本机公网 IPv4 并写入阿里云 A 记录。
   - **勾选“解析为内网 IP（仅局域网内访问）”**：不请求公网 IP 服务，改用本机内网 IPv4；页面会列出检测到的所有局域网 IPv4，点击选择要解析的地址（可点“重新检测”刷新），例如同一 Wi-Fi 下的手机访问 `http://lss.doer.ltd:8080` 会解析到该内网地址。
2. 在阿里云 RAM 控制台新建子账号，仅授予 `AliyunDNSFullAccess`（或仅含 `alidns:DescribeDomainRecords`、`alidns:UpdateDomainRecord`、`alidns:AddDomainRecord`、`alidns:UpdateDomainRecordRemark` 的自定义策略），为其创建 AccessKey。**不要使用主账号 AccessKey**。
3. 在“DDNS 同步”页填写 AccessKey ID、AccessKey Secret、主域名（例如 `doer.ltd`）和主机记录（默认 `lss`，也可填 `www`、`download`、`@` 等）。
4. 点击 **测试连接 / 读取记录**：验证 Key 与域名权限，并列出该域名下所有 A 记录；点击列表中的记录可自动填入主机记录。
5. 点击 **立即同步 IP**：按当前“外网/内网”选择确定目标 IP，在阿里云上查找匹配的 A 记录；不存在则新建（TTL 600，并通过 `UpdateDomainRecordRemark` 自动写入备注 `From LanShareSharp`），已存在但值不同则更新（不改动已有备注），已一致则不变。备注写入失败（例如 RAM 策略缺少 `alidns:UpdateDomainRecordRemark`）不会影响解析记录创建。
6. 打开 **自动同步 IP 到阿里云（每 5 分钟检查一次）**：应用运行期间每 5 分钟检查目标 IP（外网模式查公网 IP，内网模式取所选内网 IP），未变化时跳过阿里云 API 调用；变化时自动更新。切换外网/内网或更换内网 IP 后会清空上次同步记录，让自动同步重新写入一次。

实现说明：

- 阿里云官方提供 .NET SDK：`AlibabaCloud.SDK.Alidns20150109`（配合 `AlibabaCloud.OpenApiClient`）；本项目为避免引入额外依赖、保持单文件发布轻量，在 `LanShareSharp.Core` 中直接实现阿里云公开的 RPC 签名协议（`AliyunRpcSigner`，HMAC-SHA1）与 `IAliyunDnsClient` / `AliyunDnsClient`，调用同一套阿里云 DNS `2015-01-09` API（`DescribeDomainRecords` / `UpdateDomainRecord` / `AddDomainRecord` / `UpdateDomainRecordRemark`），签名算法已用阿里云官方示例向量验证。
- 外网模式依次从 `4.ipw.cn`、`api.ipify.org`、`ifconfig.me/ip`、`icanhazip.com`、`myip.ipip.net` 获取公网 IP，任一成功即返回；内网模式完全不访问这些公网回显服务。
- 内网模式会在本机可用的局域网 IPv4 中选择一个（界面默认选第一个，可手动切换并重新检测）；解析为内网 IP 后，只有与服务器处于可互通内网网段的设备才能访问该域名。
- AccessKey Secret 通过 Windows DPAPI（当前用户）加密后以 Base64 存于 `ui-settings.json`，不会写入日志；换 Windows 用户或换机器需要重新输入。
- 外部访问还需要在路由器做端口转发，并要求宽带具备真实公网 IP（非 CGNAT）。由于 LSS 尚无登录鉴权，建议优先使用 Tailscale/ZeroTier 等私有网络，或在前面加带 HTTPS 与认证的反向代理（Caddy/Nginx），不要直接把可写共享暴露到公网。
- 核心同步逻辑 `AliyunDnsSyncService`、`PublicIpService`、`AliyunDnsClient` 均在跨平台的 `LanShareSharp.Core` 中，后续 CLI / 树莓派版本可直接复用。

## 跨平台 CLI 与树莓派部署

`src/LanShareSharp.Cli` 只依赖 `LanShareSharp.Core` 与 .NET 8 运行时，没有任何 Windows 专用 API。

```powershell
# 在 Windows 上直接体验 CLI
dotnet run --project src/LanShareSharp.Cli -c Release -- --config .\shares.json

# 只校验配置（字段、目录存在性、重复端口），不启动监听
dotnet run --project src/LanShareSharp.Cli -c Release -- --config .\shares.json --check

# 不指定配置文件时使用默认配置目录：
#   Windows: %AppData%\LanShareSharp\shares.json
#   Linux:   ~/.config/LanShareSharp/shares.json（可用 LSS_DATA_DIR 覆盖）
dotnet run --project src/LanShareSharp.Cli -c Release
```

`shares.json` 与 WPF 版格式完全一致（数组）：

```json
[
  {
    "name": "媒体库",
    "port": 8080,
    "rootPath": "/mnt/media",
    "allowWrite": false,
    "enabled": true
  },
  {
    "name": "共享盘",
    "port": 8081,
    "rootPath": "/srv/share",
    "allowWrite": true,
    "enabled": true
  }
]
```

树莓派 / Linux 发布与 systemd 示例：

```bash
# Linux 三个目标任选：linux-x64（x64 服务器 / PC）、linux-arm64（树莓派 64 位）、linux-arm（树莓派 32 位 armhf）
# 在 x64 开发机上交叉发布自包含单文件（无需在目标设备上安装 .NET）

# 树莓派 64 位 / arm64
dotnet publish src/LanShareSharp.Cli/LanShareSharp.Cli.csproj -c Release -r linux-arm64 \
  --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -o publish/cli-linux-arm64

# 树莓派 32 位 / arm（armhf）
dotnet publish src/LanShareSharp.Cli/LanShareSharp.Cli.csproj -c Release -r linux-arm \
  --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -o publish/cli-linux-arm

# 普通 Linux x64
dotnet publish src/LanShareSharp.Cli/LanShareSharp.Cli.csproj -c Release -r linux-x64 \
  --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -o publish/cli-linux-x64

# 复制到设备后运行
./LanShareSharp.Cli --config /etc/lansharesharp/shares.json
```

```ini
# /etc/systemd/system/lansharesharp.service
[Unit]
Description=LanShareSharp file sharing
After=network-online.target
Wants=network-online.target

[Service]
ExecStart=/opt/lansharesharp/LanShareSharp.Cli --config /etc/lansharesharp/shares.json
Restart=on-failure

[Install]
WantedBy=multi-user.target
```

> 注意：Linux 下监听 1024 以下端口需要 root 或 `CAP_NET_BIND_SERVICE`；建议使用 1024 以上端口。CLI 收到 `SIGTERM` 会优雅停止全部 Kestrel 监听。

## 测试

测试项目位于 `src/LanShareSharp.Test`，与参考项目一致使用无第三方依赖的控制台测试运行器。

```powershell
dotnet restore LanShareSharp.sln
dotnet run --project src/LanShareSharp.Test -c Release
```

| 测试组 | 内容 |
| --- | --- |
| `share-config` | 配置校验、运行时状态/待应用检测、Clone、JSON 忽略运行时字段 |
| `config-store` | 首次生成默认配置、读写往返、空列表、重复 Id 修正、损坏文件备份恢复、指定 JSON 配置文件（CLI 路径） |
| `network-helper` | 端口占用/拒绝访问友好错误、空闲端口分配、访问地址生成、局域网地址过滤 |
| `web-assets` | 内嵌 HTML/CSS/JS/SVG 资源完整性（含页内查看器节点与接口引用） |
| `web-api` | 通过 `IShareHostFactory` 抽象在回环地址启动真实 Kestrel：浏览、上传（重命名/覆盖/中文名/空文件/非法名/中断清理/6 路并发）、下载、Range、预览安全、文件夹与多选流式 ZIP、新建/删除、只读共享、路径穿越防护、端口释放后重启 |
| `desktop-services` | 开机启动命令行生成、临时注册表子键 Run 项读写、托盘/阿里云偏好（含外网/内网模式与内网 IP）存取、DPAPI 加解密、单实例互斥量与唤醒事件、`IShareConfigStore` / `IShareHostFactory` / `IShareHost` 接口抽象 |
| `aliyun-dns` | 阿里云 RPC 签名（官方示例向量）、客户端请求/分页/错误映射、公网 IP 回退、A 记录新建/更新/跳过与跳过 API 调用、新建记录自动写入备注 `From LanShareSharp`（更新不改备注、备注失败不影响创建）；内网模式下使用指定/自动检测的内网 IP 且不请求公网 IP 服务（全部离线 mock，不访问真实阿里云） |
| `ui-smoke` | WPF 离屏渲染：标题栏三个窗口按钮与图标样式、`WindowChrome` 配置、四标签页、偏好设置页与独立“DDNS 同步”页（含内外网切换与内网 IP 列表）、1240×800 布局；截图输出到测试 `bin` 目录 |

## 发布与 GitHub Actions

工作流位于 `.github/workflows/release.yml`：

- 推送 `v*` 标签（如 `v1.3`）或手动触发（填写 `version`）时运行；
- `test`：`dotnet restore` → `dotnet build LanShareSharp.sln -c Release`（Core + CLI + WPF）→ 运行全部离线测试；
- `build`：矩阵打包 **framework-dependent** 与 **self-contained** 两种 WPF 单文件 exe，校验产物只有一个 exe 后压缩上传；
- `cli-linux`：在 Ubuntu runner 上按矩阵发布 **linux-x64 / linux-arm64 / linux-arm（32 位 armhf）** 三个自包含单文件 CLI 并分别打包为 `tar.gz`；
- `release`：标签触发时自动创建 GitHub Release 并附加两个 Windows zip 与三个 Linux tar.gz。

发版只需：

```powershell
git tag v1.3
git push origin v1.3
```

本地发布 WPF 单文件：

```powershell
# 框架依赖（体积小，需安装 .NET 8 运行时）
dotnet publish src/LanShareSharp/LanShareSharp.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:GenerateDocumentationFile=false -o publish/framework-dependent

# 自包含（双击即用，无需安装运行时）
dotnet publish src/LanShareSharp/LanShareSharp.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:GenerateDocumentationFile=false -o publish/self-contained
```

## HTTP 接口摘要

| 方法与路径 | 说明 |
| --- | --- |
| `GET /` | 内嵌网页管理界面（含页内媒体查看器） |
| `GET /api/info` | 共享名称、是否可写 |
| `GET /api/list?path=` | 目录列表（不返回上传中的临时文件） |
| `GET /api/download?path=` | 文件直传（支持 Range）；目录返回流式 ZIP |
| `GET /api/view?path=` | 安全类型在线预览（支持 Range，供查看器与 `<video>` 使用） |
| `POST /api/upload?dir=&name=&overwrite=` | 请求体为原始文件流，单请求单文件，可并发；需 `X-LSS-Request: 1` |
| `POST /api/mkdir` | JSON `{ "path": "当前目录", "name": "新文件夹" }`；需 `X-LSS-Request: 1` |
| `POST /api/delete` | JSON `{ "dir": "当前目录", "names": ["a.txt", "b"] }`；需 `X-LSS-Request: 1` |
| `POST /api/zip` | 表单 `dir=` 与重复的 `name=`，流式返回 ZIP |

上传先写入同目录的 `.lss-upload-<guid>.tmp`，完成后原子重命名；中断或失败会自动清理临时文件。

## 性能设计

- Kestrel 仅启用 HTTP/1.1：浏览器对同一源可并发约 6 条连接，正好用于多文件并发传输；每个共享独立监听端口。
- 上传/下载使用 1 MiB 缓冲区流式复制，大文件不进入内存；关闭请求体大小限制、关闭最低速率限制，避免大文件或慢客户端被提前断开。
- ZIP 打包采用 `NoCompression` 顺序流式写出，不在服务端落盘、不压缩，适合局域网带宽；每个条目异步复制。
- 视频播放直接走 `/api/view` 的 Range 响应，拖动进度条时按需读取，不会让手机先下载整段视频。
- 本机回环参考测试：6 × 16 MB 并发上传约 0.76 s（约 127 MB/s）；96 MB 目录打包下载约 0.32 s（约 300 MB/s）；32 MB 文件直传约 0.24 s。实际速度取决于网卡、交换机、无线环境与磁盘。

## 安全说明

- 本工具面向**可信局域网**，没有账号/密码鉴权，请勿将端口直接映射到公网。
- 只读共享在服务端强制校验写接口，并非仅隐藏按钮。
- 写操作要求自定义请求头 `X-LSS-Request: 1`，跨站表单无法直接调用；同时没有配置 CORS。
- 在线预览仅对白名单类型返回安全 MIME（HTML/JS/CSS 等文本以 `text/plain` + `nosniff` 返回），其他文件一律作为附件下载。
- 路径校验跨平台统一拒绝 `..`、反斜杠/正斜杠、盘符、ADS 冒号、Windows 保留名与符号链接；Linux 下 `rootPath` 可使用 `/` 或 `~` 展开后的绝对路径（CLI 不自动展开 `~`，请写绝对路径）。

## 项目结构

```text
LanShareSharp.sln                    # 解决方案：Core + CLI + WPF + Test
.github/workflows/release.yml        # 测试 → 双版本单文件打包 → GitHub Release
src/LanShareSharp.Core/              # 跨平台核心（net8.0，仅依赖 Microsoft.AspNetCore.App）
  Models/ShareConfig.cs              # 配置与运行时状态、校验
  Services/Abstractions.cs           # IShareHost / IShareHostFactory / IShareConfigStore
  Services/ConfigStore.cs            # JSON 配置持久化（支持指定配置文件路径）
  Services/ShareServer.cs            # ShareServer : IShareHost；ShareServerFactory : IShareHostFactory
  Services/WebApi.cs                 # 目录/上传/下载/预览/ZIP/删除与跨平台路径安全
  Services/NetworkHelper.cs          # 局域网地址探测、空闲端口、友好错误
  Services/WebAssets.cs              # 内嵌网页资源读取
  Services/AliyunDnsClient.cs        # 阿里云 RPC 签名、DNS 客户端、配置与记录模型
  Services/PublicIpService.cs        # 多回显源获取本机公网 IPv4
  Services/AliyunDnsSyncService.cs   # 新建/更新/跳过 A 记录同步逻辑
  Web/                               # 浏览器端：index.html / app.css / app.js / favicon.svg（含页内查看器）
src/LanShareSharp.Cli/               # 跨平台命令行宿主（net8.0）
  Program.cs                         # --config / --check / Ctrl+C / SIGTERM，适配树莓派
src/LanShareSharp/                   # Windows WPF 管理端（net8.0-windows）
  LanShareSharp.csproj               # UseWPF + UseWindowsForms（仅托盘 NotifyIcon）
  Views/TitleBar.xaml(.cs)           # 自定义标题栏：图标、版本、最小化/最大化·还原/关闭
  Views/MainWindow.xaml(.cs)         # 左侧列表 + 四标签页（共享设置/使用说明/偏好设置/DDNS 同步）+ 状态栏 + 托盘/开机启动/生命周期
  Themes/DarkTheme.xaml              # 深色主题、WindowChrome、标题栏按钮、表单/开关样式
  Services/StartupService.cs         # 开机启动（HKCU Run + --minimized）
  Services/UiSettings.cs             # 托盘/阿里云 DDNS 偏好 ui-settings.json
  Services/SecretProtector.cs        # Windows DPAPI 加解密 AccessKey Secret
  Services/TrayIcon.cs               # WinForms NotifyIcon 托盘图标与右键菜单
  Services/SingleInstance.cs         # 单实例命名互斥量 + 命名事件唤醒已有窗口
  App.xaml(.cs)                      # 单实例入口：重复启动时通知已有实例并退出
  Assets/app.ico                     # 应用与窗口图标
src/LanShareSharp.Test/              # 控制台测试运行器（8 组离线测试）
  Program.cs / TestRunner.cs
  ShareConfigTests.cs / ConfigStoreTests.cs / NetworkHelperTests.cs
  WebAssetTests.cs / WebApiTests.cs / DesktopServicesTests.cs / AliyunDnsTests.cs / UiSmokeTests.cs
```
