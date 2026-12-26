# 安装板助手离线候选包

仅用于隔离验收。目标为 Windows 10 x64、SOLIDWORKS 2021 SP5.1、.NET Framework 4.8。安装使用本机匹配的三份 SOLIDWORKS API 互操作库。请保留本次解压目录用于校验与卸载。尚未签名，请仅运行来源和哈希均已核实的本地构建。

关闭 SOLIDWORKS，在解压目录打开管理员 Windows PowerShell 5.1 x64，依次执行以下命令。检查失败时停止，不覆盖旧版。

    .\Setup.ps1 Check
    .\Setup.ps1 Install
    .\Setup.ps1 Verify

启动 SOLIDWORKS，在“工具 → 插件”中手动启用 SWPlateAssistant。安装程序不设置自动启动。首次使用先在“安装板助手 → 模板配置”确认图框、纸幅、比例、文字样式与标题栏映射。先用样件副本，在“零件出图、坐标补标与交付”入口核对方向与基准。复核坐标、孔注、厚度和遮挡后再确认另存。存在歧义时放弃预览，不交付加工。

## 卸载与回滚

关闭 SOLIDWORKS 后，在原解压目录用相同管理员账户执行以下命令。

    .\Setup.ps1 Uninstall

卸载清理这个构建的文件及对应注册项，保留当前用户的 %LOCALAPPDATA%\SWPlateAssistant\profiles.json 和所有图纸。若校验提示已安装文件变更，停止并核实版本，勿手工清理注册表。需要回滚时卸载当前版本，再用保留的上一版安装包安装。配置如有变更，请使用自己留存的兼容配置备份。
