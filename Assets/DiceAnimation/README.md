# 3D 桌面骰子

`Assets/main.unity` 的 `Canvas/DiceRollPanel` 在点击「开始游戏」后启用。按下「投骰子」会截取当前游戏画面（包括 UI），将它贴到临时 3D 场景的托盘上。透视镜头始终垂直正对截图，截图按原比例铺满画面，全程不平移、不倾斜、不缩放。两颗倒角骰子各自以随机朝向、速度和自旋落下。

托盘拥有独立的 3D 物理世界、四边隐形挡墙和防飞出碰撞体。两颗骰子需要平放且连续稳定，系统才读取实际朝上的点数并显示算式；斜靠或叠骰时会补投一次，不会凭空取点。骰子画面淡出后，角色按总点数沿云路走格，最多走到终点。读档会取消当前回合并关掉托盘画面。

模型由 `Runtime/TabletopDieModel.cs` 生成，点数几何和朝上判定共用同一套面定义；配色沿用旧像素骰面。托盘的截图材质和接触阴影使用 `Assets/Resources/DiceTableSurface.shader`。无需将临时 3D 场景加入构建列表。

## 保留的像素动画资源

- `Art/Frames`：24 张原生 64×64 透明像素帧，使用 Point 过滤、无压缩、无 Mip Map。
- `Art/Faces`：6 张与动画同尺寸、同色板的正面点数图，依次对应 1–6 点。
- `Prefabs/DiceAnimation.prefab`：拖到任意 UGUI Canvas 下即可复用，已配置帧引用。
- `Runtime/DiceAnimationPlayer.cs`：仅依赖 UGUI Image，不需要 Animator 或第三方插件。

默认不自动播放，12.5 fps，每轮 1.92 秒，默认使用不受 Time.timeScale 影响的 UI 时间。

## 可调用接口

持有 `DiceAnimationPlayer` 组件引用后调用：

```csharp
dice.Play();
dice.PlayLoop();
dice.Pause();
dice.Resume();
dice.Stop();
```

- `Play()`：从头播放一轮，完成后保留最后一帧；重复调用会重新开始，不叠加播放任务。
- `PlayToFace(Sprite)`：从头播放一轮，完成时先替换为指定骰面，再调用 `Completed`；返回是否成功开始播放。
- `PlayLoop()`：从头循环，直到调用 `Stop()` 或禁用组件。
- `Pause()` / `Resume()`：暂停和继续，保留当前进度；停止后调用继续不会开始播放。
- `Stop()`：停止并复位到第一帧；禁用组件或物体也会停止并复位。
- `IsPlaying` / `IsPaused` / `CurrentFrame` / `FrameCount` / `ClipDuration`：只读状态。
- `Completed`：UnityEvent，只在单次自然播放结束时触发，停止、禁用和循环不会触发。

运行时需保持物体和组件启用后再调用播放方法。

如需重新接线：打开主场景，在编辑器菜单选择 `Tools > Dice Animation > Install Cloud Route Dice`；已有面板会复用，不会自动进入运行模式。
