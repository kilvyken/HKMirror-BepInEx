# 兼容性

## 行为兼容

状态：**部分兼容，需游戏内验证**。

已实现：

- PlayerData 常用 Get/Set 路径；
- 强类型和动态反射访问；
- BeforeOrig、AfterOrig、WithOrig 三类 On Hook；
- IL Hook 与 IEnumerator 状态机目标；
- Hook 的惰性安装、取消订阅和插件卸载清理。

可能存在差异：

- 多订阅者调用顺序与特定 MMHOOK 版本的细节；
- 反射生成器对少数复杂嵌套泛型签名的表示；
- RuntimeDetour 对 Unity/Mono 内部方法的支持范围；
- 上游针对 MMHOOK 已生成事件所做的特殊转发逻辑；
- 不同 Hollow Knight 版本的 API 生成差异。

## 源码兼容

状态：**生成后部分兼容**。

重点保留：

- `HKMirror.PlayerDataAccess`
- `HKMirror.Reflection`
- `HKMirror.Reflection.InstanceClasses`
- `HKMirror.Reflection.StaticClasses`
- `HKMirror.Reflection.SingletonClasses`
- `HKMirror.Hooks.OnHooks`
- `HKMirror.Hooks.ILHooks`
- `OnType.Delegates/BeforeOrig/AfterOrig/WithOrig`

无法保证：

- 被生成器跳过的复杂签名；
- 生成命名冲突时与上游完全相同的取名；
- 上游内部、未文档化的 Generator API；
- 对原 Modding API 入口类型行为的源码兼容。

## 二进制兼容

状态：**不承诺**。

虽然保留了程序集名与 `2.1.0.0` AssemblyVersion，但旧模组还可能绑定到：

- 上游生成出的具体类型和事件签名；
- Modding API 或 MMHOOK 类型；
- 特定 Hollow Knight 版本的方法签名；
- MonoMod 的特定 ABI。

因此推荐所有依赖方在 BepInEx 目标环境中重新编译。不要把“相同程序集名”理解为可直接替换 DLL。

## 游戏版本

生成器以用户提供的 `Assembly-CSharp.dll` 为事实来源。每次升级或降级 Hollow Knight 后，应清理 `HKMirror/Generated` 并重新运行生成器和构建。
