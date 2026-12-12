# 恢复基地指挥官模型

基地指挥官原版模型是 Renderpeople 的 **Eric Rigged 001**。两天的场景共用他的原始骨架、白衬衫和黑马甲。模型或材质无法加载时，游戏会临时显示蓝色站服角色。指挥官站立时会抬腕查看并点击表盘。绿色短条仅用于待机动画，玩家无需操作。

## 在另一台开发机恢复

如果已有本地备份 `Eric001-Commander.unitypackage`，先在 Unity 打开工程，退出播放模式，通过 `Assets → Import Package → Custom Package…` 选中备份并导入全部四项。重新打开 `12_LunarStation_DayOne` 检查指挥官外观。备份包含原始 FBX、材质和两张贴图，保留了原有资源标识，无需重新生成场景。请将备份保留在本地。

可运行 PlayMode 测试 `CommanderUniformMotionTests.BothDaysUseEricWithTheFullImportedSkinAndTexturedMaterials` 核对两个场景的骨架和贴图。`StationPlayerUpgradeTests.StationaryCommanderChecksHisWristTerminalAndStopsWhenHeWalks` 会在检查袖口和表盘后保存 `Logs/FieldScience/commander-eric-watch.png`。

## 从原始模型安装

如果只有原始压缩包，按下列步骤安装。仓库随附 Unity 导入设置与项目材质。模型来源见 [Renderpeople 官方页面](https://renderpeople.com/free-3d-people/)，使用范围见[提供方条款](https://renderpeople.com/general-terms-and-conditions/)。

1. 关闭 Unity。把本目录 `UnityImport` 里的 `Eric001` 文件夹及同级的 `Eric001.meta` 复制到 `Assets/_LunarEscape/Art/Commander/`。保留内含的 `.meta` 文件，场景通过其中的 GUID 找到模型和材质。
2. 从已取得的模型包选择 **Unity 版 FBX**，将以下三个原始文件放进对应位置。表中的路径均相对于 `Assets/_LunarEscape/Art/Commander/Eric001/`。

   | 文件 | 放置位置 |
   | --- | --- |
   | `rp_eric_rigged_001_u3d.fbx` | 直接放在该目录 |
   | `rp_eric_rigged_001_dif.jpg` | `tex/` |
   | `rp_eric_rigged_001_norm.jpg` | `tex/` |

3. 用 Unity **6000.6.1f1** 打开工程，等待导入结束。打开 `12_LunarStation_DayOne` 可检查站服指挥官是否显示并带有贴图。需要重新安装到两个基地场景时，可在编辑器运行 `Lunar Escape → Eric 001 → Install Commander (Both Days)`。

CI 或其他开发机也要先放好上述文件，再运行指挥官相关的 PlayMode 测试。原始模型和贴图所在的 Unity 目录已被 Git 忽略。
