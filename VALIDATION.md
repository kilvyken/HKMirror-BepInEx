# 验证记录

## 已执行的静态验证

- 两个项目均为 `net472`；
- 两个项目均声明 `AnyCPU` 与 `Prefer32Bit=false`；
- 解决方案 Debug/Release 的 `Any CPU` 都映射到两个项目的 `Any CPU`；
- 项目 XML 可解析；
- 主运行时没有 `Modding`、`MMHOOK_Assembly-CSharp` 或 `MMHOOK_PlayMaker` 编译依赖；
- 所有 Detour 和 IL Manipulator 均设计了取消订阅/卸载清理路径；
- 包内没有游戏、Unity、PlayMaker、BepInEx 或 MonoMod DLL；
- C# 文件通过基础词法括号平衡检查；
- 生成源码目录默认只包含说明和占位文件；
- 源码清单和 ZIP SHA-256 在打包阶段生成。

详细机器可读结果位于 `validation-report.json`。

## 未执行

当前制作环境中没有：

- `dotnet`、`msbuild`、`xbuild`、`mcs` 或 `csc`；
- Hollow Knight 的 `Assembly-CSharp.dll`；
- PlayMaker/Unity 参考程序集；
- BepInEx 5 Mono 运行环境。

因此没有完成：

- C# 实际编译；
- 生成器对真实游戏程序集的运行；
- BepInEx 插件加载测试；
- PlayerData 读写测试；
- On Hook 多订阅链测试；
- IL Hook 和 IEnumerator 状态机测试；
- Hollow Knight 游戏内功能回归。

本包应视为“可构建兼容移植源码基线”，不能标记为已发布、已编译或已通过游戏内验证。

## 建议的真实验证矩阵

1. 在目标 Hollow Knight 安装上运行完整生成器；
2. 检查 `GENERATION_REPORT.txt` 中的跳过项；
3. Release/Any CPU 编译解决方案；
4. 只安装 HKMirror，确认 BepInEx 日志中无类型加载错误；
5. 用测试插件验证 PlayerDataAccess；
6. 分别验证 BeforeOrig、AfterOrig 和一个/多个 WithOrig 订阅者；
7. 验证普通方法和 IEnumerator 方法的 IL Hook；
8. 退出到主菜单、切换存档、关闭游戏，确认 Hook 清理没有异常；
9. 用至少一个实际依赖 HKMirror 的模组重新编译并回归测试。
