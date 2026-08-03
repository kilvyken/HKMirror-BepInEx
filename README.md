# HKMirror BepInEx 5 Mono 兼容移植

这是一个面向 Hollow Knight **BepInEx 5 Mono** 的 HKMirror 兼容移植基线。

它保留 `HKMirror` 程序集名、主要命名空间和常用 API 形状，并将原先依赖 `Modding.Mod`、`MMHOOK_Assembly-CSharp` 与 `MMHOOK_PlayMaker` 的加载和 Hook 架构改为：

- `BaseUnityPlugin` 生命周期；
- `MonoMod.RuntimeDetour.Hook` 的惰性 On Hook；
- `HookEndpointManager` 的 IL Hook；
- 不依赖 Modding API 的缓存反射运行时；
- 从玩家自己的 `Assembly-CSharp.dll` 生成强类型 API。

## 为什么交付包不直接包含数千个生成文件

HKMirror 的公开 API 与 Hollow Knight 的具体游戏程序集强绑定。把某一个游戏版本生成的数千个包装器和 Hook 文件直接打包，会让其他版本在类型加载或 Hook 时出现签名错误。

此外，在制作本移植时，检查到的上游仓库根目录没有许可证文件。因此本包没有复制上游生成源码，而是提供独立实现的兼容运行时和本地代码生成器。生成器只读取你本机合法安装中的游戏程序集，并在本地生成对应版本的源码。

## 目录

```text
HKMirror-BepInEx.sln
HKMirror/                 BepInEx 插件和兼容运行时
HKMirror.Generator/       游戏版本相关源码生成器
scripts/                  静态验证工具
build.ps1                 Windows 一键生成、构建和整理
build.sh                  Mono/Linux 构建脚本
COMPATIBILITY.md          三层兼容性说明
PORTING_NOTES.md          架构和 API 映射
VALIDATION.md             已完成与未完成的验证
NOTICE.md                 来源与许可证说明
```

## 环境要求

- Hollow Knight PC Mono 版；
- BepInEx 5 Mono；
- .NET Framework 4.7.2 Developer Pack 或能够构建 `net472` 的 MSBuild/.NET SDK；
- BepInEx `core` 中的 RuntimeDetour/MonoMod 组件；
- 不要把游戏 DLL、Unity DLL 或 BepInEx DLL提交到本项目。

## Windows 构建

在 PowerShell 中执行：

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\build.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight"
```

脚本会依次：

1. 构建 `HKMirror.Generator.exe`；
2. 读取游戏的 `hollow_knight_Data/Managed/Assembly-CSharp.dll`；
3. 生成 PlayerData 属性、反射包装器、On Hooks 与 IL Hooks；
4. 构建 `HKMirror.dll`；
5. 把可部署文件放到 `dist/BepInEx/plugins/HKMirror/`；
6. 像 SFCore 一样，把 `HKMirror.dll` 自动部署到游戏的 `BepInEx/plugins/HKMirror/`（只要构建时能解析到游戏自带的 BepInEx）。

只为少量类型生成 API，可减少首次构建规模：

```powershell
.\build.ps1 -GameRoot "D:\Games\Hollow Knight" -Type GameManager,HeroController,HealthManager,PlayerData
```

注意：使用 `-Type` 过滤后，未生成类型的强类型 API 不存在；动态 `.Reflect()` 回退仍可使用。

## 手动生成

```powershell
dotnet build .\HKMirror.Generator\HKMirror.Generator.csproj -c Release

.\HKMirror.Generator\bin\Release\net472\HKMirror.Generator.exe `
  --managed "D:\Games\Hollow Knight\hollow_knight_Data\Managed" `
  --bepinex-core "D:\Games\Hollow Knight\BepInEx\core" `
  --output ".\HKMirror\Generated"

dotnet build .\HKMirror\HKMirror.csproj -c Release -p:GameRoot="D:\Games\Hollow Knight"
```

生成后请查看 `HKMirror/Generated/GENERATION_REPORT.txt`。其中会列出因泛型、不可见类型、`ref/out`、native/internal-call 或签名冲突而跳过的成员。

## 安装

把构建出的 `HKMirror.dll` 放到：

```text
Hollow Knight/BepInEx/plugins/HKMirror/HKMirror.dll
```

只要构建时 `-p:GameRoot` 指向游戏目录（或自动探测到游戏安装），`HKMirror.csproj` 的 `CopyPluginToGame` target 会在每次 `dotnet build` 后自动把 `HKMirror.dll`/`.xml`/`.pdb` 部署到游戏插件的 `BepInEx/plugins/HKMirror/`（与 SFCore 行为一致），无需手动复制。`dist/` 中的整理产物仍会保留，用于打包分发。

RuntimeDetour 和 MonoMod DLL 应使用 BepInEx 自带版本，不要在插件目录重复放置另一套版本。

## API 示例

### PlayerData

```csharp
using HKMirror;

PlayerDataAccess.health -= 1;
```

`health` 等强类型属性由生成器从当前游戏版本生成。未生成时仍可使用：

```csharp
PlayerDataAccess.Set("health", PlayerDataAccess.Get<int>("health") - 1);
```

### 反射

```csharp
using HKMirror.Reflection;

var reflected = healthManager.Reflect();
reflected.enemyType = 6;
```

当对应类型已生成时，`Reflect()` 返回强类型 `HealthManagerR`；否则使用 `object` 回退重载并返回 `dynamic`。

### On Hook

```csharp
using HKMirror.Hooks.OnHooks;

OnGameManager.BeforeOrig.IncreaseGameTimer += args =>
{
    UnityEngine.Debug.Log(args.timer);
};
```

Hook 在第一个订阅者加入时才创建，最后一个订阅者移除时释放。`WithOrig` 使用 Action/Func 形式的 `orig` 链。

### IL Hook

```csharp
using HKMirror.Hooks.ILHooks;

ILGameManager.IncreaseGameTimer += il =>
{
    // MonoMod.Cil 修改逻辑
};
```

IEnumerator 方法会尝试对 `GetStateMachineTarget()` 结果安装 IL Hook。

## 重要限制

- 这是兼容移植基线，不是上游数千个生成文件的逐文件复制。
- 依赖 HKMirror 的旧模组通常需要在 BepInEx 环境中重新编译。
- `ref/out`、指针、泛型方法、不可见签名和 native/internal-call 方法会被生成器跳过。
- IL Hook 对游戏版本和 MonoMod 版本非常敏感。
- 当前交付包未在真实 Hollow Knight/BepInEx 环境中编译或进游戏验证，详见 `VALIDATION.md`。
