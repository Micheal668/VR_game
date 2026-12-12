# 基地指挥官的自动同步

基地指挥官原版模型是 Renderpeople 的 **Eric Rigged 001**。两天的场景共用他的原始骨架、白衬衫和黑马甲。模型或材质无法加载时，游戏会临时显示蓝色站服角色。指挥官站立时会抬腕查看并点击表盘。绿色短条仅用于待机动画，玩家无需操作。

## 换电脑

1. 安装 Git，使用能读取[私有角色仓库](https://github.com/Micheal668/VR_game-Eric001)的 GitHub 账号登录。本项目使用系统 Git 的凭据，不在代码中保存令牌。
2. 拉取包含同步脚本的游戏分支。在新目录中可直接执行

   ```sh
   git clone --branch codex/vr-headset-collision-fixes --single-branch https://github.com/Micheal668/VR_game.git
   ```

3. 用 Unity 6000.6.1f1 打开项目。首次打开时，编辑器会获取 `unity-v1` 版本的 FBX、漫反射贴图和法线贴图，校验 SHA-256，配合仓库中 `UnityImport` 的材质和 `.meta` 恢复原有引用。无需导入资源包或重新生成场景。

成功后打开 `12_LunarStation_DayOne` 即可看到白衬衫、黑马甲的指挥官。资源齐全时不会再次访问私有仓库，游戏运行时不需要 Git。同步仅补齐缺失的文件，保留已有的本地修改。

如果网络中断或 Git 尚未登录，确认可以读取私有仓库后重开项目，或在非播放状态选择 `Lunar Escape → Eric 001 → Sync Original Model`。此操作不需要选择文件。

## 离线备份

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

专门验证 Eric 的 PlayMode 测试需要能读取私有资源仓库或已有本地模型。原始模型和贴图所在的 Unity 目录已被公开仓库的 Git 忽略。
