# HKMirror BepInEx 使用指南（全功能 · 全接口）

> 本文档基于本仓库当前代码与生成产物编写，覆盖 HKMirror BepInEx 5 Mono 移植版的全部公开功能与接口：
> PlayerData 访问、强类型/动态反射、On Hook、IL Hook、Hook 运行时与日志、代码生成器、构建与自动部署。
>
> 适用版本：`2.1.0-bepinex.1`（`AssemblyVersion 2.1.0.0`），BepInEx 5 Mono，Hollow Knight PC Mono 版。

---

## 目录

1. [这是什么](#1-这是什么)
2. [环境要求](#2-环境要求)
3. [构建与自动部署](#3-构建与自动部署)
4. [在模组中引用 HKMirror](#4-在模组中引用-hkmirror)
5. [PlayerDataAccess —— 存档数据访问](#5-playerdataccess--存档数据访问)
6. [反射 API](#6-反射-api)
7. [On Hook —— 方法钩子](#7-on-hook--方法钩子)
8. [IL Hook —— 方法 IL 修改](#8-il-hook--方法-il-修改)
9. [HookRuntime —— 钩子运行时](#9-hookruntime--钩子运行时)
10. [日志](#10-日志)
11. [代码生成器 HKMirror.Generator](#11-代码生成器-hkmirrorgenerator)
12. [生成规模一览（本机 Steam 版游戏）](#12-生成规模一览本机-steam-版游戏)
13. [已知限制与跳过规则](#13-已知限制与跳过规则)
14. [把旧模组迁移到本移植版](#14-把旧模组迁移到本移植版)
15. [常见问题](#15-常见问题)
16. [风险代码标注与潜在错误](#16-风险代码标注与潜在错误)

---

## 1. 这是什么

HKMirror 是**被其他模组调用的公共库**，不是单一功能模组。本移植版将原版依赖
`Modding.Mod`、`MMHOOK_Assembly-CSharp`、`MMHOOK_PlayMaker` 的架构改为：

- `BaseUnityPlugin` 生命周期（`Awake`/`OnDestroy`）；
- `MonoMod.RuntimeDetour.Hook` 的惰性 On Hook；
- `HookEndpointManager` 的 IL Hook；
- 不依赖 Modding API 的缓存反射运行时；
- 从玩家自己的 `Assembly-CSharp.dll` 生成强类型 API。

### 公开命名空间总览

| 命名空间 | 内容 |
|---|---|
| `HKMirror` | 插件入口 `HKMirrorMod`、`PlayerDataAccess` |
| `HKMirror.Runtime` | `HookRuntime`（钩子生命周期管理） |
| `HKMirror.Reflection` | `ReflectionHelper`、`Extensions`、`DynamicMirror`、`StaticMirror` |
| `HKMirror.Reflection.InstanceClasses` | 生成：2489 个实例反射包装器（`GameManagerR` 等） |
| `HKMirror.Reflection.StaticClasses` | 生成：55 个静态类反射包装器 |
| `HKMirror.Reflection.SingletonClasses` | 生成：6 个常用单例静态转发（`GameCamerasR`、`GameManagerR`、`HeroControllerR`、`InputHandlerR`、`SceneDataR`、`UIManagerR`） |
| `HKMirror.Hooks.OnHooks` | 生成：2449 个 On Hook 类（`OnGameManager` 等） |
| `HKMirror.Hooks.ILHooks` | 生成：2449 个 IL Hook 类（`ILGameManager` 等） |

> 规模数字来自本机 `Hollow Knight` 的 `Assembly-CSharp.dll`（3484 个类型），
> 不同游戏版本生成结果不同，详见 [第 12 节](#12-生成规模一览本机-steam-版游戏)。

---

## 2. 环境要求

- Hollow Knight PC Mono 版（正版安装，游戏目录含 `hollow_knight_Data/Managed/Assembly-CSharp.dll`）；
- BepInEx 5 Mono（游戏目录含 `BepInEx/core/BepInEx.dll`）；
- .NET Framework 4.7.2 Developer Pack，或能构建 `net472` 的 MSBuild/.NET SDK；
- Windows 下推荐 PowerShell 5.1+；Linux/macOS 可用 `build.sh`（需要 `mono` 或 `dotnet`）。

---

## 3. 构建与自动部署

### 3.1 一键构建（Windows）

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\build.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight"
```

参数说明：

| 参数 | 必填 | 说明 |
|---|---|---|
| `-GameRoot` | 是 | 游戏根目录（含 `hollow_knight_Data` 与 `BepInEx`） |
| `-Configuration` | 否 | `Debug` / `Release`，默认 `Release` |
| `-Type` | 否 | 只生成指定类型（逗号/多次传参），例如 `-Type GameManager,HeroController` |

脚本依次执行：构建生成器 → 读取游戏 `Assembly-CSharp.dll` 生成 API → 构建
`HKMirror.dll` → 整理到 `dist/BepInEx/plugins/HKMirror/` → **自动部署到游戏插件目录**。

### 3.2 自动部署（与 SFCore 行为一致）

`HKMirror/HKMirror.csproj` 内置 MSBuild target `CopyPluginToGame`
（`AfterTargets="Build"`，条件：自动解析到游戏自带的 `BepInEx`）：

- 每次 `dotnet build` 完成后，自动把 `HKMirror.dll` / `.xml` / `.pdb` 复制到
  `<游戏目录>/BepInEx/plugins/HKMirror/`；
- 只拷贝这三个文件，0Harmony / MonoMod / RuntimeDetour 一律使用 BepInEx core
  自带版本，不会重复放置；
- `SkipUnchangedFiles=true`，文件未变化时不重写；
- `dist/` 中的整理产物仍保留，用于打包分发。

因此以下任意方式构建都会自动部署到游戏插件目录：

```powershell
# 方式 1：显式传游戏目录
dotnet build .\HKMirror\HKMirror.csproj -c Release -p:GameRoot="D:\Games\Hollow Knight"

# 方式 2：自动探测（常见 Steam/GOG 路径、HOLLOW_KNIGHT_ROOT 环境变量）
dotnet build .\HKMirror\HKMirror.csproj -c Release

# 方式 3：IDE 直接构建解决方案
dotnet build .\HKMirror-BepInEx.sln -c Release
```

> 注意：自动探测会依次检查 `-p:GameRoot` → `HOLLOW_KNIGHT_ROOT` 环境变量 →
> 常见安装路径（`C:\Program Files (x86)\Steam\...`、`D:/E: SteamLibrary`、`C:/D:/E: Games` 等）
> → HKtools 平铺引用目录（仅作引用兜底，**不会**触发自动部署）。

### 3.3 Linux/macOS

```bash
./build.sh "/path/to/Hollow Knight" Release
```

### 3.4 手动生成（跳过生成器复用已有产物）

```powershell
dotnet build .\HKMirror\HKMirror.csproj -c Release -p:GameRoot="D:\Games\Hollow Knight"
```

> 换游戏版本后，请删除 `HKMirror/Generated` 再重新构建，否则旧生成代码可能与新版本签名不匹配。

---

## 4. 在模组中引用 HKMirror

在你的 BepInEx 5 模组项目中：

1. 添加对构建产物的引用（`dist/BepInEx/plugins/HKMirror/HKMirror.dll` 或游戏插件目录中的 DLL）；
2. 添加 `BepInEx/core/BepInEx.dll` 引用（`Private=false`）；
3. 添加游戏 `hollow_knight_Data/Managed/Assembly-CSharp.dll` 等引用（`Private=false`）；
4. 在插件启动后（`Awake` 或更晚）再使用 HKMirror 的 API。

```csharp
using BepInEx;
using HKMirror;              // PlayerDataAccess
using HKMirror.Hooks.OnHooks; // OnGameManager 等
using HKMirror.Hooks.ILHooks; // ILGameManager 等
using HKMirror.Reflection;    // Reflect() 扩展、ReflectionHelper、SingletonClasses

[BepInPlugin("your.mod.id", "YourMod", "1.0.0")]
public class YourMod : BaseUnityPlugin
{
    private void Awake()
    {
        Logger.LogInfo("loaded");
    }
}
```

> 不需要引用 `Modding.dll`、`MMHOOK_Assembly-CSharp.dll`、`MMHOOK_PlayMaker.dll`。

---

## 5. PlayerDataAccess —— 存档数据访问

命名空间：`HKMirror`。静态类 `PlayerDataAccess`，分为两部分：

### 5.1 强类型属性（生成，推荐）

构建时生成器读取 `PlayerData` 的实例字段，为每个字段输出同名静态属性。
本机游戏共生成 **1526 个**属性，例如：

```csharp
using HKMirror;

// 读
bool met      = PlayerDataAccess.MARKOTH_encountered;
int  geo      = PlayerDataAccess.geo;
int  maxHp    = PlayerDataAccess.maxHealth;
string scene  = PlayerDataAccess.respawnScene;

// 写（属性的 setter 自动调用对应的 SetBool/SetInt/SetFloat/SetVector3/SetString）
PlayerDataAccess.health -= 1;
PlayerDataAccess.geo += 100;
PlayerDataAccess.maxHealth = 9;
```

- 基础类型（bool/int/float/string/Vector3）走 `GetBool/GetInt/...` 对应通道；
- 其他类型走 `GetVariable<T>/SetVariable<T>`；
- 使用前 `PlayerData.instance` 必须已就绪（进入游戏存档后），否则抛
  `InvalidOperationException("PlayerData.instance is not ready.")`。

### 5.2 动态 Get/Set（回退，恒可用）

未生成强类型属性时（例如用了 `-Type` 过滤），仍可用按名字的通用接口：

```csharp
using HKMirror;

int health = PlayerDataAccess.Get<int>("health");
PlayerDataAccess.Set("health", health - 1);

float hp = PlayerDataAccess.Get<float>("maxHealth");
PlayerDataAccess.Set("maxHealth", hp);
```

支持类型：`bool`、`int`、`float`、`string`、`Vector3`，其余交给
`PlayerData.GetVariable<T>/SetVariable<T>`。

完整签名：

```csharp
public static T Get<T>(string name);
public static void Set<T>(string name, T value);
```

---

## 6. 反射 API

命名空间：`HKMirror.Reflection`（及子命名空间）。用于读写游戏类型的**私有/公有**
字段、属性、方法，不依赖 Modding API。

### 6.1 类型专用 `.Reflect()` 扩展（生成，推荐）

构建后 `Extensions` 为每个可反射类型生成强类型 `Reflect()` 重载
（本机共 **2489 个**），返回对应的 `*R` 包装器：

```csharp
using HKMirror.Reflection;

var hero = HeroController.instance.Reflect();       // HeroControllerR
hero.ATTACK_COOLDOWN_TIME = 0.3f;                   // 直接读写私有字段（实例属性）

var gm = GameManager.instance.Reflect();            // GameManagerR
gm.EnterHero(true);                                 // 直接调用实例方法
gm.AddToScenesVisited("Fungus2_09");                // 带参数调用
```

包装器公开约定：

- 实例成员：直接作为属性/方法暴露；
- 静态成员：以静态属性/方法暴露；
- 原始实例保存在 `orig` 字段：`var real = hero.orig;`
- 包装器基类 `InstanceClassWrapper<TInstance>` 提供 `GetField/SetField/CallMethod` 等受保护方法。

### 6.2 静态类反射 `StaticClasses`（生成）

对全是静态成员的类（工具类），包装器放在 `HKMirror.Reflection.StaticClasses`
（本机 **55 个**），成员以静态形式访问：

```csharp
using HKMirror.Reflection.StaticClasses;

var objs = FlingUtilsR.SpawnAndFling(config, spawnPoint, offset); // 静态方法
float t  = TimeManagerR._cameraShakeTimeScale;                   // 静态字段
```

### 6.3 单例静态转发 `SingletonClasses`（生成）

对 6 个常用单例（`GameCameras`、`GameManager`、`HeroController`、`InputHandler`、
`SceneData`、`UIManager`），提供免拿实例的静态转发。内部通过
`ReflectionHelper.GetSingleton` 解析 `instance/Instance/singleton/Singleton`，
实例未就绪时抛 `InvalidOperationException`：

```csharp
using HKMirror.Reflection.SingletonClasses;

float atkCd = HeroControllerR.ATTACK_COOLDOWN_TIME;   // 常量字段
UIManagerR.uiState = GlobalEnums.UIState.PAUSED;      // 可读写属性
var rocks = SceneDataR.geoRocks;                      // 场景数据列表
```

### 6.4 动态回退（未生成类型的兜底）

未生成强类型包装器的类型，`Reflect()` 回退到 `dynamic`（`DynamicMirror`），
成员按名字解析、走与强类型包装器相同的缓存反射：

```csharp
using HKMirror.Reflection;

dynamic someObj = anything.Reflect();
var v = someObj.somePrivateField;      // 读
someObj.somePrivateField = v;          // 写
```

> 访问**不存在的成员**会抛 `RuntimeBinderException`（动态绑定失败），
> 无法像强类型包装器那样编译期检查，请先对照 `GENERATION_REPORT.txt` 确认成员存在。

显式创建动态镜像：

```csharp
DynamicMirror mirror = anything.ReflectDynamic();     // DynamicMirror
object original = mirror.Original;                    // 原始对象
```

静态类型的动态访问：

```csharp
using HKMirror.Reflection.StaticClasses;

dynamic statics = StaticMirror.For<SomeStaticClass>();  // 或 StaticMirror.For(typeof(...))
var x = statics.SomeStaticField;
```

> ⚠️ **风险（动态回退 `DynamicMirror`）**：`anything.Reflect()` 在类型未生成强类型包装器时会回退到 `dynamic`（`DynamicMirror`）。其字段/属性读写在反射失败时会 `return false` / `result = null`（`HKMirror/Reflection/DynamicMirror.cs:25-26, 52-53, 82-83, 109-110`，共 11 处）。调用方若忽略返回值，后续访问得到 `null`，会在**远离出错点的地方**才抛 `NullReferenceException`。关键读写请改用语义更强的强类型 `*R` 包装器或 `PlayerDataAccess` 强类型属性。

### 6.5 `ReflectionHelper` —— 手写反射（完整接口）

缓存 FieldInfo/PropertyInfo/MethodInfo 的 ConcurrentDictionary，遍历基类查找
私有成员；重载解析支持精确参数类型匹配与按实参类型选择。

```csharp
using System.Reflection;
using HKMirror.Reflection;

// —— MemberInfo 获取（带缓存，找不到抛 Missing*Exception）——
FieldInfo   fi = ReflectionHelper.GetFieldInfo(typeof(PlayerData), "health");
PropertyInfo pi = ReflectionHelper.GetPropertyInfo(typeof(GameManager), "instance");
MethodInfo  mi1 = ReflectionHelper.GetMethodInfo(typeof(PlayerData), "GetInt");          // 任意重载
MethodInfo  mi2 = ReflectionHelper.GetMethodInfo(typeof(PlayerData), "GetInt", true, typeof(string)); // 精确签名
MethodInfo  mi3 = ReflectionHelper.GetMethodInfo(typeof(X), "Static", false);            // 静态

// —— 字段读写 ——
int hp = ReflectionHelper.GetField<PlayerData, int>(pd, "health");
ReflectionHelper.SetField(pd, "health", hp - 1);
int stat = ReflectionHelper.GetField<int>(typeof(Constants), "SomeConst");   // 静态
ReflectionHelper.SetField(typeof(Constants), "SomeConst", 42);              // 静态写
object v = ReflectionHelper.GetField(instance, "name");                     // 运行时类型

// —— 属性读写 ——
int p = ReflectionHelper.GetProperty<HeroController, int>(hc, "MP");
ReflectionHelper.SetProperty(hc, "MP", 5);
var s = ReflectionHelper.GetProperty<string>(typeof(GameManager), "instance"); // 静态属性

// —— 方法调用 ——
object r1 = ReflectionHelper.CallMethod(instance, "Method", arg1, arg2);             // 按实参解析
var r2 = ReflectionHelper.CallMethod<TClass, TReturn>(instance, "Method", args);     // 泛型化
object r3 = ReflectionHelper.CallMethod(typeof(Statics), "Method", args);            // 静态
ReflectionHelper.InvokeMethod(instance, "Method", new[]{typeof(int)}, new object[]{1}); // 精确重载

// —— 成员（字段或属性均可）——
object m = ReflectionHelper.GetMember(instance, "name");        // 字段优先，字段不存在读属性
ReflectionHelper.SetMember(instance, "name", value);
object sm = ReflectionHelper.GetStaticMember(typeof(T), "X");   // 静态字段/属性
ReflectionHelper.SetStaticMember(typeof(T), "X", value);

// —— 单例解析 ——
object singleton = ReflectionHelper.GetSingleton(typeof(HeroController));
object custom   = ReflectionHelper.GetSingleton(typeof(X), "custom", "Custom"); // 自定义字段名优先
```

> `CallMethod` 无法区分重载或实参含 `null` 时请用 `InvokeMethod`（显式传参数类型）。

> ⚠️ **风险（`ReflectionHelper.GetSingleton` 静默回退）**：单例字段名非常规时，`GetSingleton` 会静默返回 `null`（`HKMirror/Reflection/ReflectionHelper.cs:213-234`，空 `catch` 在 227-230）。调用方未判空会直接 `NullReferenceException`。自定义单例字段名请用 `GetSingleton(type, "customName")` 显式指定（见 [§16](#16-风险代码标注与潜在错误)）。

---

## 7. On Hook —— 方法钩子

命名空间：`HKMirror.Hooks.OnHooks`。对游戏中每个可表示的方法生成一个静态类
`On<类型名>`（本机 **2449 个**，覆盖 **12312 个**方法）。

每个方法在类内对应 4 个区域：

```
OnGameManager
├── Delegates      （参数包类 + Before/After/With 三组 delegate）
├── BeforeOrig     （调用前事件）
├── AfterOrig      （调用后事件，可改写返回值）
└── WithOrig       （携带 orig 链的事件）
```

### 7.1 BeforeOrig —— 调用前

```csharp
using HKMirror.Hooks.OnHooks;

OnGameManager.BeforeOrig.AddToScenesVisited += args =>
{
    // args.self 是调用对象；scene 等参数以公有字段形式暴露
    UnityEngine.Debug.Log($"进入场景：{args.scene}");
};
```

- 参数包类名为 `Delegates.Params_<方法名>`，字段为 `self` + 各参数；
- 只读视角，修改 `args` 字段不会影响原调用参数（如需篡改参数请用 IL Hook）。

### 7.2 AfterOrig —— 调用后 / 改写返回值

```csharp
// void 方法：只有 args，没有返回值参数
OnHeroController.AfterOrig.TakeHealth += args =>
{
    UnityEngine.Debug.Log("HP 发生变化");
};

// 非 void 方法：用 ret 接收原返回值，返回新值即可改写
OnGameManager.AfterOrig.FindTransitionPoint += (args, ret) =>
{
    if (ret == null) UnityEngine.Debug.LogWarning("没找到过渡点");
    return ret;                 // 多个订阅者按订阅顺序链式变换
};
```

- 非 void 方法：delegate 签名为 `(Params args, 返回类型 ret)`，返回值即替换值；
- **void 方法**没有返回值参数；
- **IEnumerator 方法不生成 AfterOrig**（避免把“返回 IEnumerator”误当成协程完成），
  需要请在 `WithOrig` 或 IL Hook 中处理。

### 7.3 WithOrig —— 携带 orig 链（最灵活）

```csharp
OnHeroController.WithOrig.TakeHealth += (orig, self, amount) =>
{
    UnityEngine.Debug.Log($"原 HP={self.health} 扣 {amount}");
    orig(self, amount);          // 手动调用原始方法（链中下一项）
    UnityEngine.Debug.Log($"现 HP={self.health}");
};
```

- 静态方法没有 `self`，参数从 `orig` 后直接开始，例如
  `OnGameManager.WithOrig.CountBits += (orig, val) => orig(val) * 2;`；
- 带返回值方法返回 `TReturn`，必须 `return` 调用结果；
- 重载方法的事件名带参数类型后缀，例如
  `OnGameManager.WithOrig.SetLoadedGameData_String_Int32`、`..._SaveGameData_Int32`。

### 7.4 事件签名速查（`OnType.Delegates`）

| 形式 | delegate 签名 |
|---|---|
| Before | `void (Params_<方法> args)` |
| After（void） | `void (Params_<方法> args)` |
| After（有返回值） | `<返回> (Params_<方法> args, <返回> ret)` |
| With | `<返回> (Func/Action orig, self?, 参数...)` |

### 7.5 生命周期与注意事项

- **惰性创建**：第一个订阅者加入时才创建 RuntimeDetour，最后一个移除时立即释放；
- **卸载清理**：BepInEx 插件卸载时 `HookRuntime` 统一清理；
- **异常隔离**：单个订阅者抛异常只调用 `ReportSubscriberException` 记日志，**不阻断其他订阅者，也不会继续上抛**；原调用会按「Hook 未触发」继续执行。⚠️ **注意**：只有在 `_logger` 已配置时才会留下日志，未配置 logger 时异常被完全吞掉、无任何痕迹（见 [§16](#16-风险代码标注与潜在错误)）。
- `WithOrig` 构造成链，每个 hook 收到的 `orig` 指向链中下一项；
- 订阅前确认游戏对象/单例已就绪，避免在 `Awake` 早期访问未初始化状态。

### 7.6 完整示例：同时使用三类

```csharp
public sealed class SampleHooks
{
    public void Install()
    {
        OnGameManager.BeforeOrig.AddToScenesVisited += args =>
            UnityEngine.Debug.Log($"进入场景 {args.scene}");

        OnHeroController.AfterOrig.TakeHealth += args =>
            UnityEngine.Debug.Log("扣血发生");

        OnHeroController.WithOrig.AddHealth += (orig, self, amount) =>
            orig(self, Mathf.Max(0, amount));   // 不允许扣负血
    }

    public void Uninstall()
    {
        // 事件 remove 即可：-= 同一 lambda 引用，或使用具名字段
        // OnHeroController.WithOrig.AddHealth -= handler;
    }
}
```

---

## 8. IL Hook —— 方法 IL 修改

命名空间：`HKMirror.Hooks.ILHooks`。对每个可表示的方法生成 `IL<类型名>` 类
（本机 **2449 个**，**12312 个**事件），事件类型为 `MonoMod.Cil.ILContext.Manipulator`。

### 8.1 基础用法

```csharp
using MonoMod.Cil;
using HKMirror.Hooks.ILHooks;

ILHeroController.TakeHealth += il =>
{
    var cursor = new ILCursor(il);
    // 示例：定位到某处 IL 后插入一段委托调用（按目标方法实际 IL 调整）
    cursor.GotoNext(i => i.MatchCall<HeroController>("get_health"));
    cursor.EmitDelegate<Func<int, int>>(hp => Mathf.Max(0, hp));
};
```

- 订阅时调用 `HookEndpointManager.Modify(target, manipulator)`；
- 取消订阅调用 `Unmodify`，卸载时全部撤销；
- 重载方法事件名同样带参数类型后缀（`ILGameManager.SetLoadedGameData_String_Int32`）。

### 8.2 IEnumerator / 迭代器方法

对于编译器生成状态机的方法，目标自动切换到状态机的 `MoveNext`：

```csharp
// 假设某方法返回 IEnumerator，生成器已把目标指向其状态机 MoveNext
ILGameManager.BeginSceneTransitionRoutine += il =>
{
    // 此时修改的是状态机 MoveNext 的 IL
};
```

### 8.3 注意

- IL Hook 对游戏版本与 MonoMod 版本非常敏感，升级游戏后需重新生成并验证；
- 需要 `MonoMod.Cil`（`BepInEx/core/MonoMod.Cil.dll` 自带）与 `Mono.Cecil` 知识。

---

## 9. HookRuntime —— 钩子运行时

命名空间：`HKMirror.Runtime`。公开 API 用于让你的钩子随 BepInEx 卸载一并清理：

```csharp
using HKMirror.Runtime;

// 1) 登记 IDisposable，卸载时自动 Dispose（逆序）
var detour = new Hook(...);
HookRuntime.Track(detour);

// 2) 登记清理回调，卸载时逆序执行
HookRuntime.RegisterCleanup(() =>
{
    OnHeroController.WithOrig.TakeHealth -= myHandler;
});

// 3) 订阅者异常上报（内部：记到 BepInEx 日志）
HookRuntime.ReportSubscriberException(ex);
```

> ⚠️ **风险（`ReportSubscriberException` 静默吞异常）**：该函数仅在 `_logger != null` 时记录异常（`HKMirror/Runtime/HookRuntime.cs:51-57`），且**不会重抛**。日志通道未初始化时，所有被吞的订阅者异常无任何输出，表现为「某功能偶尔不生效」却找不到原因。调试期请确保 BepInEx 日志已启用（详见 [§16](#16-风险代码标注与潜在错误)）。

- `DisposeAll` 由插件 `OnDestroy` 内部调用，无需手动触发；
- 生成代码的静态清理登记会跨同 AppDomain 重初始化保留，可安全重复加载。

---

## 10. 日志

插件入口：

```csharp
using HKMirror;

// 插件 GUID / 名称 / 版本常量（公开）
const string guid = HKMirrorMod.PluginGuid;       // "themulhima.hkmirror.bepinex"
string name      = HKMirrorMod.PluginName;        // "HKMirror"
string ver       = HKMirrorMod.PluginVersion;     // "2.1.0.1"
string disp      = HKMirrorMod.DisplayVersion;    // "2.1.0-bepinex.1"

// 生成 hook 调度器内部使用：向 BepInEx 日志输出错误（公开）
HKMirrorMod.DoLogError(someExceptionOrObject);
```

> `HKMirrorMod.Instance` 是 `internal`（仅程序集内部使用），外部模组请勿直接访问；
> `DoLogError` 在插件 `Awake` 之后才可用。

---

## 11. 代码生成器 HKMirror.Generator

独立 `net472` 控制台程序，读取你本机合法安装的游戏程序集，生成对应版本的源码，
输出到 `HKMirror/Generated`。

```powershell
dotnet build .\HKMirror.Generator\HKMirror.Generator.csproj -c Release

.\HKMirror.Generator\bin\Release\net472\HKMirror.Generator.exe `
  --managed "D:\Games\Hollow Knight\hollow_knight_Data\Managed" `
  --bepinex-core "D:\Games\Hollow Knight\BepInEx\core" `
  --output ".\HKMirror\Generated" `
  --type GameManager,HeroController   # 可选：只生成指定类型
```

| 参数 | 说明 |
|---|---|
| `--managed` | 游戏 `hollow_knight_Data/Managed` 目录 |
| `--bepinex-core` | 游戏 `BepInEx/core` 目录 |
| `--output` | 生成源码输出目录（默认由 build 脚本传入 `HKMirror/Generated`） |
| `--type` | 可选，可多次；只生成指定类型的 API |

生成后务必查看 `HKMirror/Generated/GENERATION_REPORT.txt`，里面列出：
生成计数与全部被跳过成员及原因（泛型、不可见类型、`ref/out`、native 等）。

---

## 12. 生成规模一览（本机 Steam 版游戏）

来源：`GENERATION_REPORT.txt`（输入 `Assembly-CSharp.dll`，3484 个类型）。

| 产物 | 数量 |
|---|---|
| On Hook 类 / 方法 | 2449 / 12312 |
| IL Hook 类 / 方法 | 2449 / 12312 |
| PlayerData 强类型属性 | 1526 |
| 反射 `Reflect()` 扩展重载 | 2489 |
| 反射字段 / 方法 / 属性 | 14586 / 10421 / 1130 |
| 实例反射包装器 | 2489（`InstanceClasses`） |
| 静态类反射包装器 | 55（`StaticClasses`） |
| 单例静态转发 | 6（`SingletonClasses`） |
| 跳过成员 | 439（原因见报告） |

---

## 13. 已知限制与跳过规则

生成器默认跳过以下成员（保证生成项目可编译、运行时安全失败）：

- 泛型类型与泛型方法；
- 非 public / 不可见的顶层类型；
- 返回值或参数类型无法从 HKMirror 程序集引用的成员；
- `ref`、`out`、指针、varargs 参数；
- abstract、runtime、native、internal-call 方法；
- Action/Func 参数超过 16 个的方法；
- 生成后 C# 标识符冲突的成员。

其他注意事项：

- 强类型 API 未生成时，动态 `.Reflect()` / `PlayerDataAccess.Get<T>` 回退仍可用；
- IL Hook 对游戏版本与 MonoMod 版本高度敏感；
- 多订阅者调用顺序与特定 MMHOOK 版本细节可能有差异；
- **二进制兼容不承诺**：旧模组请在本移植版基础上重新编译；
- 升级/降级游戏版本后：删除 `HKMirror/Generated` → 重新运行生成器 → 重新构建。

---

## 14. 把旧模组迁移到本移植版

1. 把模组改为 BepInEx 5 Mono 项目（`net472`，引用 `BepInEx/core/BepInEx.dll`）；
2. 引用本仓库构建出的 `HKMirror.dll`；
3. 移除 `Modding.dll`、`MMHOOK_Assembly-CSharp.dll`、`MMHOOK_PlayMaker.dll` 引用；
4. 保留 `using HKMirror...`，重新编译；
5. 对照 `GENERATION_REPORT.txt` 修复被跳过的 API（改动态反射/IL Hook 回退）；
6. 在目标 Hollow Knight 版本中逐个验证 On/IL Hook。

---

## 15. 常见问题

**Q：`PlayerDataAccess.xxx` 报找不到成员？**
A：该属性未生成。用 `PlayerDataAccess.Get<T>("xxx")` 动态访问，或重新运行完整生成器。

**Q：`ManagedDir is not set` / `BepInExCoreDir is not set`？**
A：构建时传 `-p:GameRoot=<游戏目录>`，或设置环境变量 `HOLLOW_KNIGHT_ROOT`；
或直接使用 `build.ps1 -GameRoot ...`。

**Q：构建成功但游戏里没加载？**
A：确认 DLL 已部署到 `<游戏目录>/BepInEx/plugins/HKMirror/HKMirror.dll`
（构建自动部署见 [3.2](#32-自动部署与-sfcore-行为一致)），并检查
`BepInEx/LogOutput.log` 是否有加载报错。

**Q：Hook 没有触发？**
A：确认订阅在方法实际调用之后才挂上（惰性创建）；IEnumerator 方法看
[8.2](#82-ienumerator--迭代器方法)；签名冲突重载用带类型后缀的事件名。

**Q：游戏升级后 Hook 报签名错误？**
A：删除 `HKMirror/Generated`，重新构建，让生成器按新版本生成 API。

**Q：`GetSingleton` 返回 null？**
A：该单例尚未创建或字段名不是常规名。用 `GetSingleton(type, "customName")` 指定字段名。

---

## 16. 风险代码标注与潜在错误

> 本节把本仓库中「兜底 / 容错 / 静默吞异常」性质的代码逐一标出，并说明它们在什么情况下会触发错误。
> 这些代码绝大多数是**生成器自动织入**或**手写反射容错**，目的是防止单个模组把游戏搞崩；
> 代价是失败时往往**不抛异常、不留痕迹**，表现为「功能偶尔失效」却难以定位。

| # | 风险代码位置 | 兜底方式 | 可能触发的错误 / 现象 |
|---|---|---|---|
| 1 | `HKMirror/Runtime/HookRuntime.cs:51-57`（`ReportSubscriberException`） | 仅当 `_logger != null` 时记日志，且**不重抛** | 日志通道未初始化时，所有订阅者异常被**完全吞掉、无任何输出**；表现为「某 Hook 不生效」却查不到原因 |
| 2 | `HKMirror/Generated/Hooks/**`（约 49,000 个 `try/catch`） | 每个被 Hook 的原版方法都被 `try { … } catch { ReportSubscriberException }` 包裹 | 订阅者抛异常后，原调用按「Hook 未触发」继续执行，**副作用丢失**；异常被统一吞掉（见 #1） |
| 3 | `HKMirror/Reflection/DynamicMirror.cs:25-26, 52-53, 82-83, 109-110`（共 11 处） | 反射读写失败 `return false` / `result = null` | 调用方忽略返回值时，后续访问得到 `null`，在**远离出错点**处才抛 `NullReferenceException` |
| 4 | `HKMirror/Reflection/ReflectionHelper.cs:213-234`（空 `catch` 在 227-230） | `GetSingleton` 字段名非常规时静默 `return null` | 调用方未判空直接 `NullReferenceException`；自定义单例字段名须用 `GetSingleton(type, "customName")` |
| 5 | 全仓仅 **1 处** `finally` | 异常路径无统一资源/状态回收 | 清理逻辑只走 `catch`；生成 Hook 在异常后不恢复状态，存在理论上的状态不一致窗口 |
| 6 | 全仓约 **53 处** `return null/false/0/-1`（魔法兜底返回） | 失败时返回「安全默认值」 | 依赖调用方自觉判空/判 0；漏判即埋下 `NRE` 或逻辑静默错误 |

### 16.1 排障建议
- 调试时**务必确保 BepInEx 日志已启用**，否则被吞的订阅者异常毫无痕迹；
- 可用 `HKMirrorMod.DoLogError(...)` 主动挂接日志，或在调试构建里对 `ReportSubscriberException` 加断点；
- 反射访问优先用**强类型 `*R` 包装器 / `PlayerDataAccess` 强类型属性**，减少手写 `DynamicMirror` / `ReflectionHelper` 的静默兜底；
- 任何 `GetSingleton` / `DynamicMirror` 的返回结果都**先判空再使用**。

### 16.2 说明
- 全仓**无** `TODO` / `FIXME` / `HACK` 标记，也基本无中文「兜底/容错/降级」注释；
- 此前统计到的 1,333 处「兜底」字样实际是 TextMeshPro 的 `m_FallbackFontAssets` / `fallbackMaterial` 等**字体回退（font fallback）特性命名**，并非容错代码，本文不再单列。

---

_本文档与 `COMPATIBILITY.md`（兼容性）、`PORTING_NOTES.md`（移植说明）、
`VALIDATION.md`（验证状态）配合阅读。_
