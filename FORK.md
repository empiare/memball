# MemBall 修改版（MemBall 外观 + Mem Reduct 清理能力）

在原版 MemBall（yydsyin/memball，MIT）基础上，把清理能力扩展到 Mem Reduct 的全部内存区域；
外观与交互保持 MemBall 原样（悬浮球、单击清理、贴边收起、托盘、定时清理等）。

## 新增功能

**8 个清理区域**（右键菜单 →「清理区域」可快捷勾选；「设置」窗口 →「清理区域」也可配置，写入 settings.txt）：

| 区域 | 内核调用 | 默认 |
|---|---|---|
| 工作集（各程序占用的内存） | `MemoryEmptyWorkingSets` | ✓ |
| 系统文件缓存 | `SystemFileCacheInformationEx` | ✓ |
| 已修改页列表 | `MemoryFlushModifiedList` | ✗ |
| 待机列表（全部清除） | `MemoryPurgeStandbyList` | ✗ |
| 待机列表（低优先级） | `MemoryPurgeLowPriorityStandbyList` | ✓ |
| 刷新卷缓存 | `FlushFileBuffers`（逐卷） | ✓ |
| 注册表缓存 (Win8.1+) | `SystemRegistryReconciliationInformation` | ✓ |
| 合并内存列表 (Win10+) | `SystemCombinePhysicalMemoryInformation` | ✓ |

默认值 = Mem Reduct 的 `REDUCT_MASK_DEFAULT`（已修改页列表、待机列表全清默认关——
清完容易让系统短时变慢）。

**以管理员身份重启**：系统级区域需要管理员权限。非管理员运行时右键菜单会出现
「以管理员身份重启（清理全部区域）」：UAC 提权并以 `--restart 1` 接管单实例互斥量。
非管理员时的行为与原版一致：工作集退化为逐进程 `EmptyWorkingSet`，其余区域失败记录在诊断中。

**停用上游更新**：修改版不能被上游 release 覆盖（`AutoUpdate` 默认 false，手动检查会提示已停用）。

## Clack-Clack 桌宠联动 & 猫爪印外观

- **跟随桌宠**：每 200ms 用 `FindWindow("ClackClackSurface")` 找 Clack-Clack 的桌宠窗口（闭源 Tauri
  应用，逻辑 564×480，猫画在窗口左下）：面板停在猫左侧、底部对齐，猫走位/被拖动时跟着走；
  Clack-Clack 未运行时自动退回普通悬浮球；跟随期间不能拖球、不写 pos.txt。
  锚点比例（左侧 25.7%、下方 91%）写死在 `FollowPetTick`，上游改版式时需微调。
- **猫爪印外观**：内存环中心改为猫爪肉垫（4 趾 + 主垫，粉色渐变）+ 主垫上的百分比数字；
  提示 / 清理中 / 已释放 等状态文字移到环与网速之间的一行。
- 右键菜单与设置窗口都有「跟随 Clack-Clack 桌宠」「猫爪印外观（内存环）」开关
  （settings.txt：`followPet` / `pawBadge`，默认开）。

## 构建

```
build.bat
```

csc 用 .NET Framework 4.x 自带的（加了 `/codepage:65001`，源文件 UTF-8 无 BOM 时中文不乱码）。
产物：`MemBall.exe`（绿色便携版）、`MemBall-Setup.exe`（安装包）。

## 调试入口

```
MemBall.exe --menu out.png zh        # 渲染右键菜单
MemBall.exe --settings out.png zh    # 渲染设置窗口
MemBall.exe --report out.txt         # 诊断报告
MemBall.exe --cleantest out.txt      # 按当前设置真正跑一次清理并写结果（新增）
```

## 参考

- 清理区域与调用方式参考 henrypp/memreduct 源码（GPL-3.0；仅参考其调用 API 的方式，未拷贝代码，
  本仓库仍为 MIT）。
- 结构体与枚举数值取自 henrypp/routine 的 ntapi.h。
