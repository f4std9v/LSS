# LanShareSharp（LSS）

Windows 下的局域网高速文件共享服务：**WPF 管理端 + 内嵌 Kestrel**，单进程即可同时运行多个共享。一个端口绑定一个文件夹，启动后局域网内任何设备用浏览器打开即可浏览、上传、下载，类似轻量版 IIS 文件服务。

## 功能

- **多共享配置**：每个共享独立配置名称、端口、根目录、是否允许写入、是否随应用自动启动；配置自动保存到 `%AppData%\LanShareSharp\shares.json`。
- **桌面端界面**：参考 VideoFetch 的深色无边框布局——自定义 `WindowChrome` 标题栏（应用图标、版本号、拖动/双击最大化、**最小化 / 最大化·还原 / 关闭** 的 Path 描边图标）、左侧共享列表、可拖动分隔条、右侧“共享设置 / 使用说明”标签页、底部状态栏。
- **浏览器目录浏览**：面包屑导航、当前目录筛选、按名称/大小/修改时间排序、多选操作。
- **多文件并发上传**：默认 4 路并发（受浏览器同源连接数限制），支持拖拽多个文件、逐文件进度/速度、取消、失败提示；同名文件默认自动重命名（`name (1).ext`），也可勾选覆盖。
- **全速下载**：文件直传支持 `Range`（断点续传、视频拖动）；文件夹或选中多项通过流式 ZIP 打包下载，ZIP 采用存储模式（不压缩），避免压缩占用 CPU。
- **在线预览**：图片、视频、音频、PDF 和常见文本/代码文件可在新标签页直接打开；其他类型提示下载。
- **文件管理**：新建文件夹、删除文件/文件夹（批量），只读共享下这些入口自动隐藏。
- **安全防护**：拒绝 `..` 穿越、盘符/UNC、ADS 冒号、Windows 保留名、非法字符；拒绝访问/删除符号链接与目录联接；HTML/SVG 等不会以可执行页面形式在线渲染。
- **桌面端体验**：共享列表状态、局域网地址探测与复制、一键在浏览器打开、端口占用友好提示、关闭窗口时优雅停止所有监听。

## 运行环境

- Windows 10 / 11 x64
- 构建：.NET 8 SDK（目标框架 `net8.0-windows`）
- 运行：.NET 8 Desktop Runtime + ASP.NET Core Runtime（或使用自包含单文件发布，无需安装运行时）

## 快速开始

```powershell
# 在仓库根目录执行（使用解决方案中的主项目）
dotnet run --project src/LanShareSharp -c Release
```

或运行构建产物：

```text
src\LanShareSharp\bin\Release\net8.0-windows\LanShareSharp.exe
```

首次启动会自动创建一个默认共享（端口 `8080`，根目录为当前用户的“下载”文件夹，若端口被占用会自动选一个空闲端口）并立即启动。窗口右侧会显示局域网访问地址，把地址发给同一局域网内的电脑或手机即可访问。

> 首次监听端口时 Windows 防火墙可能弹出提示，请勾选“专用网络”并允许访问；若误点了取消，可手动放行 `LanShareSharp.exe` 或对应 TCP 端口。

## 使用说明

1. 左侧列表点击 **+ 新建共享**，填写名称、端口，选择根目录。
2. 按需开关“允许写入（上传、新建文件夹、删除）”和“应用启动时自动启动此共享”。
3. 点击 **启动共享**；若修改了正在运行的共享的端口、目录、名称或写入权限，点击 **保存并应用** 会自动重启使其生效。
4. 浏览器端：
   - 点击文件夹名或“打开”进入；点击文件名或“下载”下载文件（文件夹会打包为 ZIP）。
   - “上传文件”或直接把多个文件拖入页面，右下角传输队列显示并发进度与速度；全部成功后自动折叠，避免遮挡列表。
   - 勾选多项后可“打包下载”或“删除所选”；支持 `/` 快捷键聚焦筛选框、`Esc` 关闭弹窗。

## 测试

测试项目与参考项目一致：独立控制台测试运行器，不依赖第三方测试框架，可在本地和 GitHub Actions 直接运行。

```powershell
dotnet restore LanShareSharp.sln
dotnet run --project LanShareSharp.Test -c Release
```

覆盖内容：

| 测试组 | 内容 |
| --- | --- |
| `share-config` | 配置校验、运行时状态/待应用检测、Clone、JSON 忽略运行时字段 |
| `config-store` | 首次生成默认配置、读写往返、空列表、重复 Id 修正、损坏文件备份恢复 |
| `network-helper` | 端口占用/拒绝访问友好错误、空闲端口分配、访问地址生成、局域网地址过滤 |
| `web-assets` | 内嵌 HTML/CSS/JS/SVG 资源完整性 |
| `web-api` | 在回环地址启动真实 Kestrel：浏览、上传（重命名/覆盖/中文名/空文件/非法名/中断清理/6 路并发）、下载、Range、预览安全、文件夹与多选流式 ZIP、新建/删除、只读共享、路径穿越防护、端口释放后重启 |
| `ui-smoke` | WPF 离屏渲染：标题栏、最小化/最大化·还原/关闭图标与样式、`WindowChrome` 配置、主窗口标签页与 1240×800 布局；截图输出到测试 `bin` 目录 |

## 发布与 GitHub Actions

工作流位于 `.github/workflows/release.yml`，参考 VideoFetch 的发布流程：

- 推送 `v*` 标签（如 `v1.0.0`）或手动触发（填写 `version`）时运行；
- `test`：`dotnet restore LanShareSharp.sln` + `dotnet run --project LanShareSharp.Test -c Release`；
- `build`：矩阵打包 **framework-dependent** 与 **self-contained** 两种单文件 exe，校验产物只有一个 exe 后压缩上传；
- `release`：标签触发时自动创建 GitHub Release 并附加两个 zip。

发版只需：

```powershell
git tag v1.0.0
git push origin v1.0.0
```

本地发布单文件（产物只有一个 exe，网页资源已内嵌）：

```powershell
# 框架依赖（体积小，需安装 .NET 8 运行时）
dotnet publish src/LanShareSharp/LanShareSharp.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:GenerateDocumentationFile=false -o publish/framework-dependent

# 自包含（双击即用，无需安装运行时）
dotnet publish src/LanShareSharp/LanShareSharp.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:GenerateDocumentationFile=false -o publish/self-contained
```

## 配置

默认配置文件：`%AppData%\LanShareSharp\shares.json`，示例：

```json
[
  {
    "id": "11111111-1111-1111-1111-111111111111",
    "name": "设计资料共享",
    "port": 8080,
    "rootPath": "D:\\Share\\Design",
    "allowWrite": true,
    "enabled": true
  },
  {
    "id": "22222222-2222-2222-2222-222222222222",
    "name": "只读素材库",
    "port": 8081,
    "rootPath": "D:\\Share\\Assets",
    "allowWrite": false,
    "enabled": true
  }
]
```

- 端口不能重复；一个端口对应一个根目录、一个独立 Kestrel 实例。
- 设置环境变量 `LSS_DATA_DIR` 可将配置目录改到其他位置（便于测试或便携使用）。

## HTTP 接口摘要

| 方法与路径 | 说明 |
| --- | --- |
| `GET /` | 内嵌网页管理界面 |
| `GET /api/info` | 共享名称、是否可写 |
| `GET /api/list?path=` | 目录列表（不返回上传中的临时文件） |
| `GET /api/download?path=` | 文件直传（支持 Range）；目录返回流式 ZIP |
| `GET /api/view?path=` | 安全类型在线预览（支持 Range） |
| `POST /api/upload?dir=&name=&overwrite=` | 请求体为原始文件流，单请求单文件，可并发；需 `X-LSS-Request: 1` |
| `POST /api/mkdir` | JSON `{ "path": "当前目录", "name": "新文件夹" }`；需 `X-LSS-Request: 1` |
| `POST /api/delete` | JSON `{ "dir": "当前目录", "names": ["a.txt", "b"] }`；需 `X-LSS-Request: 1` |
| `POST /api/zip` | 表单 `dir=` 与重复的 `name=`，流式返回 ZIP |

上传先写入同目录的 `.lss-upload-<guid>.tmp`，完成后原子重命名；中断或失败会自动清理临时文件。

## 性能设计

- Kestrel 仅启用 HTTP/1.1：浏览器对同一源可并发约 6 条连接，正好用于多文件并发传输；每个共享独立监听端口。
- 上传/下载使用 1 MiB 缓冲区流式复制，大文件不进入内存；关闭请求体大小限制、关闭最低速率限制，避免大文件或慢客户端被提前断开。
- ZIP 打包采用 `NoCompression` 顺序流式写出，不在服务端落盘、不压缩，适合局域网带宽；每个条目异步复制。
- 本机回环参考测试：6 × 16 MB 并发上传约 0.76 s（约 127 MB/s）；96 MB 目录打包下载约 0.32 s（约 300 MB/s）。实际速度取决于网卡、交换机、无线环境与磁盘；千兆有线环境通常可接近线速。

## 安全说明

- 本工具面向**可信局域网**，没有账号/密码鉴权，请勿将端口直接映射到公网。
- 只读共享在服务端强制校验写接口，并非仅隐藏按钮。
- 写操作要求自定义请求头 `X-LSS-Request: 1`，跨站表单无法直接调用；同时没有配置 CORS。
- 在线预览仅对白名单类型返回安全 MIME（HTML/JS/CSS 等文本以 `text/plain` + `nosniff` 返回），其他文件一律作为附件下载。

## 项目结构

```text
LanShareSharp.sln                # 解决方案：主项目 + 测试项目
.github/workflows/release.yml    # 测试 → 双版本单文件打包 → GitHub Release
src/LanShareSharp/
  LanShareSharp.csproj           # net8.0-windows，WPF + FrameworkReference(Microsoft.AspNetCore.App)
  App.xaml / App.xaml.cs
  Views/
    TitleBar.xaml(.cs)           # 自定义标题栏：图标、版本、最小化/最大化·还原/关闭
    MainWindow.xaml(.cs)         # 左侧共享列表 + 右侧标签页 + 状态栏 + 生命周期
  Themes/DarkTheme.xaml          # 深色主题、WindowChrome、标题栏按钮、表单/开关样式
  Models/ShareConfig.cs          # 配置与运行时状态、校验
  Services/
    ConfigStore.cs               # JSON 配置持久化
    NetworkHelper.cs             # 局域网地址探测、空闲端口、友好错误
    ShareServer.cs               # 单共享 Kestrel 宿主
    WebApi.cs                    # 目录/上传/下载/预览/ZIP/删除接口与路径安全
    WebAssets.cs                 # 内嵌网页资源读取
  Web/                           # 浏览器端界面（index.html / app.css / app.js / favicon.svg）
  Assets/app.ico                 # 应用与窗口图标
LanShareSharp.Test/
  Program.cs / TestRunner.cs     # 无第三方依赖的控制台测试运行器
  ShareConfigTests.cs / ConfigStoreTests.cs / NetworkHelperTests.cs
  WebAssetTests.cs / WebApiTests.cs / UiSmokeTests.cs
```
