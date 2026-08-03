# 移植说明

## 1. 项目分类

HKMirror 是被其他模组调用的公共库，而不是单一功能模组。因此采用“公开 API 优先 + 版本相关代码生成”的方案，而不是只把入口类改成 BepInEx。

## 2. 架构映射

| 原 HKMirror 架构 | BepInEx 移植方案 |
|---|---|
| `HKMirrorMod : Mod` | `HKMirrorMod : BaseUnityPlugin` |
| `Initialize()` | `Awake()`，幂等初始化 |
| Modding API 日志 | `ManualLogSource` |
| Modding API 卸载语义 | `OnDestroy()` + HookRuntime 统一清理 |
| `MMHOOK_Assembly-CSharp` 的 `On.*` | `MonoMod.RuntimeDetour.Hook` 惰性创建 |
| `IL.*` | `HookEndpointManager.Modify/Unmodify` |
| MMHOOK 的 IEnumerator IL 目标 | `GetStateMachineTarget()` |
| 预生成的 PlayerData 属性 | 从本机 `Assembly-CSharp.dll` 生成 |
| 预生成反射包装器 | 从本机程序集生成，缓存反射执行 |
| 常用 Singleton 包装器 | 生成静态转发成员 + 动态回退 |
| 上游生成器依赖 Modding/MMHOOK | 独立 `net472` 控制台生成器，无编译期游戏依赖 |

## 3. 程序集与版本

主项目保持：

- AssemblyName：`HKMirror`
- RootNamespace：`HKMirror`
- AssemblyVersion：`2.1.0.0`
- TargetFramework：`net472`
- PlatformTarget：`AnyCPU`
- Prefer32Bit：`false`

BepInEx 插件版本标记为 `2.1.0-bepinex.1`。

## 4. PlayerDataAccess

基础类提供：

```csharp
T PlayerDataAccess.Get<T>(string name)
void PlayerDataAccess.Set<T>(string name, T value)
```

生成器读取 `PlayerData` 的实例字段，并输出同名静态属性。基础类型通过 `GetBool/GetInt/GetFloat/GetString/GetVector3` 与对应 Set 方法访问，其他类型使用 `GetVariable<T>/SetVariable<T>`。

字段类型不可从外部程序集引用时会跳过，原因写入生成报告。

## 5. 反射包装器

### 运行时

`ReflectionHelper` 缓存 FieldInfo、PropertyInfo 和 MethodInfo，并遍历基类查找私有成员。生成方法通过精确参数类型解析重载，避免参数为 `null` 时调用到错误重载。

### 生成输出

- `HKMirror.Reflection.InstanceClasses.*R`
- `HKMirror.Reflection.StaticClasses.*R`
- `HKMirror.Reflection.Extensions` 的类型专用 `.Reflect()` 重载
- `HKMirror.Reflection.SingletonClasses` 常用单例静态转发

无法安全放进 C# 公开签名的成员会跳过，包括非公开成员类型、开放泛型、指针、`ref/out` 方法等。

## 6. On Hook

每个生成方法提供：

- `OnType.Delegates`
- `OnType.BeforeOrig`
- `OnType.AfterOrig`
- `OnType.WithOrig`

### 生命周期

- 第一个 Before/After/With 订阅者加入时创建 RuntimeDetour；
- 没有订阅者时立即 Dispose；
- BepInEx 插件卸载时由 `HookRuntime` 再次统一清理；
- 单个 Before/After 订阅者异常会记录日志，不阻断其他订阅者；
- `WithOrig` 构造成嵌套链，每个 hook 收到的 `orig` 指向链中的下一项。

### 返回值

对于非 void 方法，AfterOrig 处理器接收当前返回值并返回替换值。多个处理器依订阅顺序逐次变换返回值。

IEnumerator 方法不生成 AfterOrig，避免把“方法返回 IEnumerator”误当成“协程执行完成”。

## 7. IL Hook

每个可表示的方法生成一个 `ILContext.Manipulator` 事件。订阅时调用 `Modify`，取消订阅时调用 `Unmodify`。插件卸载时保存的 Manipulator 会被逐一撤销。

对于 IEnumerator/迭代器方法，目标切换为状态机的 `MoveNext`。

## 8. 生成器跳过规则

默认跳过：

- 泛型类型和泛型方法；
- 非 public/不可见的顶层类型；
- 返回值或参数类型不能从 HKMirror 程序集引用的成员；
- `ref`、`out`、指针和 varargs；
- abstract、runtime、native、internal-call 方法；
- Action/Func 输入超过 16 个的方法；
- 生成后 C# 标识符发生冲突的成员。

这些规则优先保证生成项目可以编译和安全失败，而不是声称覆盖所有 CLR 签名。

## 9. 不采用 Harmony 的原因

Harmony Prefix/Postfix 很适合单一目标方法，但 HKMirror 的 `WithOrig` API 需要向订阅者暴露可调用的下一层 `orig`。RuntimeDetour 更接近原有 On Hook 调用约定，因此作为核心实现。Harmony 仍可由下游模组自行使用。

## 10. 迁移下游模组

建议步骤：

1. 将目标模组改为 BepInEx 5 Mono 项目；
2. 引用本项目生成并构建的 `HKMirror.dll`；
3. 移除 `Modding.dll`、`MMHOOK_Assembly-CSharp.dll` 和 `MMHOOK_PlayMaker.dll` 引用；
4. 保留 `using HKMirror...`，重新编译；
5. 根据 `GENERATION_REPORT.txt` 修复被跳过的 API；
6. 在目标 Hollow Knight 版本中验证每个 On/IL Hook。
