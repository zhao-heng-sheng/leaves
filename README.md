# 落叶特效 · Leaves

[![Build](https://img.shields.io/github/actions/workflow/status/zhao-heng-sheng/leaves/build.yml?label=build)](https://github.com/zhao-heng-sheng/leaves/actions/workflows/build.yml) [![Release](https://img.shields.io/github/v/release/zhao-heng-sheng/leaves?color=d97706)](https://github.com/zhao-heng-sheng/leaves/releases/latest) [![License](https://img.shields.io/github/license/zhao-heng-sheng/leaves?color=84cc16)](LICENSE) [![Demo](https://img.shields.io/badge/demo-online-0ea5e9)](https://zhao-heng-sheng.github.io/leaves/) [![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4)](https://github.com/zhao-heng-sheng/leaves/releases/latest)

一片落在 Windows 桌面上的秋天：叶子从屏幕顶端飘下来，打着旋儿落在窗口与任务栏上，慢慢在屏幕底部堆成一层叶毯，鼠标划过会把它们推开、刨出沟壑。

纯 Win32 分层窗口 + DirectComposition / Direct2D 渲染，无 WPF、无 WinForms、无 Electron，常驻后台几乎无感。

![桌面实拍：默认参数下飘落的叶子与底部叶堆](docs/screenshot.jpg)

> **在线演示（浏览器直接玩，无需安装）**：https://zhao-heng-sheng.github.io/leaves/

## 特性

- **六种叶形 × 十种叶面**：枫叶、银杏、悬铃木（梧桐）、柳叶、橡叶、心形叶；每种叶形有十种颜色状态——没黄透的（叶心还绿）、金黄、橙、枫红、深红褐、枯萎、斑驳、树荫绿、焦边、霜淡
- **每片叶子都不一样**：同一片叶形之间还叠加了逐张的色相/明度抖动、两三块大色斑、锈斑、褶皱、焦边、虫洞与叶脉深浅差异，60 张纹理没有两张完全相同
- **五套季节配色**：秋金、新绿、枯黄、霜白、暮紫，切换即时生效
- **默认就是一场大雨似的落叶**：默认密度 420 片/百万像素（1920×1080 约 870 片），调低到 120 就只剩零星几片
- **三层景深**：远处的叶子更小、更淡、下落更慢，近处的更大更清晰
- **堆积成毯**：每列独立积叶高度，落定后向两侧自然塌陷；堆顶有缓坡起伏，表面按 256 DIP 平铺两层散叶纹理，靠近看是一片压着一片，不靠几十个精灵硬堆
- **风与阵风**：稳定的侧风 + 周期性阵风，落叶会翻转（透视缩放模拟翻面）、打旋
- **鼠标交互**：光标推开空中叶子，也会在叶堆上刨出一道沟
- **托盘常驻**：右键托盘图标打开设置；退出、暂停、恢复都有
- **低占用**：1920×1080、约 870 片叶子时实测 5–9% 单核（整机 <1%），内存 ~73 MB；叶子多时自动降到 30 fps

## 快速开始

1. 运行 `dist\落叶特效.exe`（需要 .NET Framework 4.8，`dist` 里已附带 SharpDX 运行库）
2. 托盘出现叶子图标后，右键 → 设置，调到手感合适

## 从源码构建

```powershell
# 需要 .NET Framework 4.x 的 csc.exe（Windows 自带）
powershell -ExecutionPolicy Bypass -File build.ps1
```

产物输出到 `dist\落叶特效.exe`，SharpDX 的 dll 从 `lib\` 复制过去。

## 参数

| 设置 | 范围 | 说明 |
| --- | --- | --- |
| 落叶密度 | 120–2400（默认 420） | 每百万像素的叶子数，按屏幕面积缩放 |
| 下落速度 | 1–5 | 基础下落速度 |
| 飘摆幅度 | 0–100 | 左右摆动的幅度 |
| 风力 | 0–100 | 稳定侧风强度 |
| 阵风强度 | 0–100 | 周期性阵风的强弱与频率 |
| 叶片大小 | 1–6 | 叶子尺寸基准 |
| 地面积叶 | 0–100 | 叶堆的最大高度，0 表示不堆积 |
| 旋转速度 | 0–100 | 空中翻转、打旋的速度 |
| 翻转飘落 | 开/关 | 关掉后叶子只平移不旋转 |
| 鼠标扰动 | 开/关 | 光标是否推开叶子、刨叶堆 |
| 季节配色 | 五档 | 秋金 / 新绿 / 枯黄 / 霜白 / 暮紫 |

## 技术实现

- **窗口**：`WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW`，一块 DirectComposition 视觉树挂在桌面上，鼠标穿透、不进 Alt+Tab
- **渲染**：Direct2D `Bitmap` 精灵 + 逐叶 `SetTransform`；60 张 128×128 的 premultiplied 叶面（6 形 × 10 状态）在换季时一次性烘焙，缓存到下次换季；叶堆用 `PathGeometry` + 线性渐变填充，轮廓做三点平滑，堆面散叶是 256×34 的贴片按 256 DIP 平铺两层
- **模拟**：CPU 定步长积分（1/60 s），叶子对象池 3200；叶堆按 8 DIP 一列维护高度场，落定叶子的质量会向邻列扩散
- **节流**：叶子数超过 300 时整帧间隔拉到 32 ms（30 fps），肉眼几乎看不出差别，绘制调用直接减半
- **健壮性**：单实例（命名互斥 + 唤起已有窗口）、显示器增删/分辨率变化自动重建 overlay、DWM 组合状态变化重建、关屏时暂停渲染
- **无回退渲染**：显卡不支持 DirectComposition 时不显示任何东西（不做 CPU 软渲染，避免占满 CPU）

## 目录

```
src/
  Program.cs              进程装配：托盘、单实例、消息循环、每屏一个 overlay
  GpuLeafOverlayWindow.cs 分层窗口 + D2D 渲染（叶子、叶堆、鼠标反馈）
  LeafEngine.cs           叶子物理、风场、叶堆高度场与塌陷、鼠标扰动
  LeafTextures.cs         6 形 × 10 状态的叶面烘焙（HSV 变体、色斑、锈斑、焦边、虫洞）+ 叶堆散叶纹理
  LeafSettings.cs         参数模型与单位换算、配置持久化
  SettingsWindow.cs       自绘设置面板（滑块、开关、季节色卡）
  GpuContext.cs           D3D11 / DXGI / D2D / DirectComposition 的设备装配
  Native*.cs              Win32 P/Invoke
docs/                     演示页与截图
lib/                      SharpDX 程序集
```

## 更新日志

### v1.1.0

- 叶面从 6 张扩展到 60 张：每种叶形十种颜色状态（未黄透、金黄、橙、枫红、深红褐、枯萎、斑驳、树荫绿、焦边、霜淡）
- 同一叶形之间再叠加逐张的色相抖动、大色斑、锈斑、褶皱、焦边与虫洞，飘落时几乎不会看到两片相同的叶子
- 默认落叶密度 240 → 420，一屏约 870 片
- 叶堆轮廓三点平滑 + 逐列缓坡上限，修掉叶堆顶部的尖刺与死平平顶
- 叶堆表面改为两层散叶贴片（第二层淡一层），顶部到堆体的过渡不再生硬
- 在线演示同步：60 种叶面、默认密度、飘落与叶堆手感与桌面版一致

### v1.0.0

- 六种叶形、五套季节配色、三层景深、堆积成毯、风向阵风、鼠标扰动、托盘常驻

## License

MIT © 2026 zhao-heng-sheng

---

## 同系列

- 🌧 [细雨特效 · Rain](https://github.com/zhao-heng-sheng/rain) — 同一套分层窗口骨架做的雨夜版：雨丝、玻璃水流、积水涟漪与闪电