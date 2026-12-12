# 恢复基地指挥官模型

两天的基地场景支持 Renderpeople 的 **Eric Rigged 001**。未安装时，运行游戏会使用项目自带的站服角色，腕表随角色手腕移动。玩家手部有独立的网格和材质。要显示写实角色、编辑原始模型或运行其专用动画测试，请按下面的步骤安装。FBX 和贴图需从 [Renderpeople 官方页面](https://renderpeople.com/free-3d-people/)获取并在本机使用。仓库随附 Unity 导入设置与项目材质。模型的使用范围见[提供方条款](https://renderpeople.com/general-terms-and-conditions/)。

1. 关闭 Unity。把本目录 `UnityImport` 里的 `Eric001` 文件夹及同级的 `Eric001.meta` 复制到 `Assets/_LunarEscape/Art/Commander/`。保留内含的 `.meta` 文件，场景通过其中的 GUID 找到模型和材质。
2. 从已取得的模型包选择 **Unity 版 FBX**，将以下三个原始文件放进对应位置。表中的路径均相对于 `Assets/_LunarEscape/Art/Commander/Eric001/`。

   | 文件 | 放置位置 |
   | --- | --- |
   | `rp_eric_rigged_001_u3d.fbx` | 直接放在该目录 |
   | `rp_eric_rigged_001_dif.jpg` | `tex/` |
   | `rp_eric_rigged_001_norm.jpg` | `tex/` |

3. 用 Unity **6000.6.1f1** 打开工程，等待导入结束。打开 `12_LunarStation_DayOne` 可检查站服指挥官是否显示并带有贴图。需要重新安装到两个基地场景时，可在编辑器运行 `Lunar Escape → Eric 001 → Install Commander (Both Days)`。

CI 或其他开发机也要先放好上述文件，再运行指挥官相关的 PlayMode 测试。原始模型和贴图所在的 Unity 目录已被 Git 忽略。
