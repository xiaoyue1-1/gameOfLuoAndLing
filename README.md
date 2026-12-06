# gameOfLuoAndLing

一款开发中的 Unity 免费小游戏，供开发小组交流和试玩。你将沿着由种子生成的云路投骰前进，直到抵达终点。旅程可以随时在回合之间保存，下次接着走。

## 快速开始

准备 Git 和 Unity **2022.3.62f3c1**（[项目版本配置](ProjectSettings/ProjectVersion.txt)）。

1. 克隆仓库：

   ```sh
   git clone https://github.com/xiaoyue1-1/gameOfLuoAndLing.git
   ```

2. 在 Unity Hub 中添加克隆后的 `gameOfLuoAndLing` 文件夹。首次打开时需要联网，让 Unity 导入资源并下载[项目依赖](Packages/manifest.json)。
3. 打开 [Assets/main.unity](Assets/main.unity)，在 Unity 编辑器顶部点击 **Play**。主菜单选择「开始游戏」，也可以从读档入口继续已有旅程。

## 玩法

- **沿云路前进。** 新地图默认从起点到终点共 70 步。地图种子决定路线形状和格子图标；问号、双剑和感叹号目前只作提示。
- **投骰走格。** 点击右下角「投骰子」。3D 骰子停稳后，角色按朝上的总点数移动，最多走到终点。停在第 38 至 49 格时，投骰会引导角色抵达第 50 格，之后恢复普通投掷。
- **记录旅程。** 两个回合之间，可从右上角打开「旅程档案」，选择「保存旅程」或「读取档案」。共有 12 个本机手动槽位，每页 4 个，可查看存档时间、路线进度和游戏截图（如有）。

## 存档与兼容性

存档保存在 Unity 的 `Application.persistentDataPath` 下，每个槽位有独立的 `Save<槽号>/gameData.json`。游戏读取存下的地图种子、生成器版本和参数来重建原路线，并恢复角色所在格与普通投骰的随机序列进度。

已有种子的版本 1 存档继续按原算法恢复路线。缺少种子的旧档会根据原文件生成固定种子，并在下次保存时写入；旧档没有截图时会显示占位图。

## 项目结构

| 位置 | 用途 |
| :--- | :--- |
| [`Assets/main.unity`](Assets/main.unity) | 主场景，也是当前启用的构建入口 |
| [`NoiseRouteGenerator.cs`](Assets/NoiseRouteGenerator.cs) / [`CloudRouteMap.cs`](Assets/CloudRouteMap.cs) | 生成云路、显示格子图标和处理角色走格 |
| [`Assets/DiceAnimation/`](Assets/DiceAnimation/) | 3D 骰子投掷与结算；参见[模块说明](Assets/DiceAnimation/README.md) |
| [`Assets/保存，反sl与读档/`](Assets/保存，反sl与读档/) | 存读档逻辑和旅程档案界面 |
| [`CloudPath/`](Assets/Resources/CloudPath/) / [`CloudRouteMarkers/`](Assets/Resources/CloudRouteMarkers/) | 云路节点、连接组件和格子图标素材 |

## 版权与联系

本仓库的图像素材版权归依绫社及对应画师所有，保留所有权利。图像素材不适用开源许可；仓库可访问不代表授予素材使用权。未经相关权利人明确授权，不得复制、修改、转载、分发或用于商业用途。

第三方组件适用各自的许可证与版权声明。DOTween 版权归 Daniele Giardini（Demigiant）所有，适用其 [Artistic License](http://dotween.demigiant.com/license.php)；仓库保留了 [DOTween 随附说明](Assets/DOTween%201/readme.txt)及版权声明。

问题反馈或素材授权联系：**QQ 3594469083**。
