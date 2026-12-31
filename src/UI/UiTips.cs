using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    /// <summary>
    /// 全程序统一的按钮悬停提示：集中维护文案，任何按钮创建后都会自动登记一条详细说明。
    /// </summary>
    public static class UiTips
    {
        private static readonly ToolTip Shared = CreateToolTip();
        private static readonly Dictionary<string, string> Texts = BuildTexts();
        private static readonly HashSet<Control> DisabledHoverHosts = new HashSet<Control>();
        private static Control _disabledShownHost;
        private static string _disabledShownTip;

        private static ToolTip CreateToolTip()
        {
            ToolTip t = new ToolTip();
            t.InitialDelay = 350;
            t.ReshowDelay = 100;
            t.AutoPopDelay = 25000;
            t.ShowAlways = true;
            t.IsBalloon = false;
            return t;
        }

        private static Dictionary<string, string> BuildTexts()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            // 主窗口导航
            d["入口设置"] = "进入“入口设置”页：管理右键菜单底部“编辑菜单”入口的安装、修复、关闭以及入口覆盖场景。";
            d["新建菜单"] = "进入“新建菜单”页：查看资源管理器“新建”子菜单里的文件类型项，并禁用或恢复所选项目。";
            d["发送到"] = "进入“发送到”页：查看“发送到”子菜单的快捷方式，可移除或还原所选项目；只移动快捷方式，不删除源程序。";
            d["打开方式"] = "进入“打开方式”页：按文件扩展名查看、移除或还原“打开方式”候选程序。";
            d["已禁用项"] = "进入“已禁用项”页：查看本工具屏蔽的右键菜单项，可恢复所选、导出清单或撤销上次操作。";
            d["自建菜单项"] = "进入“自建菜单项”页：新增、编辑或删除本工具创建的右键菜单项，这些项可同时作用于多个右键场景。";
            d["备份与还原"] = "进入“备份与还原”页：手动创建全量备份、还原所选备份、打开备份目录，以及导出或导入规则包。";
            d["菜单分析器"] = "进入“菜单分析器”页：选择文件或文件夹，分析它的右键菜单项分别来自哪里、对应哪个文件以及是否失效。";
            d["诊断与日志"] = "进入“诊断与日志”页：重新检查入口注册、权限与运行环境，一键修复入口，并查看、打开日志目录或复制诊断报告。";

            // 入口设置
            d["安装到右键菜单"] = "按下方勾选的入口场景写入“编辑菜单”注册表项和“发送到”快捷方式，并把入口命令指向当前程序所在路径。写入前自动备份；可用“关闭入口”撤销。";
            d["重新安装入口"] = "按下方勾选的入口场景重新写入“编辑菜单”注册表项和“发送到”快捷方式，覆盖旧的入口命令并指向当前程序。写入前自动备份；不会改动其他右键菜单项。";
            d["补装缺失入口"] = "只补装当前缺失的入口场景：检查下方已勾选的入口，将缺失的“编辑菜单”注册表项和“发送到”快捷方式补齐并指向当前程序；写入前自动备份。";
            d["修复入口 / 重新指向"] = "对全部 10 类入口执行修复：重新写入并校验“编辑菜单”注册表项和“发送到”快捷方式，把入口命令重新指向当前程序所在路径。用于入口丢失、指向旧路径或右键不显示“编辑菜单”时；写入前自动备份，不修改其他右键菜单项。";
            d["关闭入口"] = "删除所有已安装位置的“编辑菜单”注册表项和“发送到”快捷方式（先自动备份并二次确认）。关闭后右键不再出现“编辑菜单”，仍可在本窗口重新安装。";

            // 通用/对话框
            d["刷新"] = "重新读取当前页面的数据并刷新列表显示（只读操作，不修改注册表）。";
            // 关于 / 出处与通用
            d["关于 / 出处"] = "打开“关于 / 出处”窗口：查看软件名称、版本与构建日期、作者出处（低调哥 原创开发）、版权声明、反抄袭使用许可、源码位置、数据保存位置和运行方式，并可一键复制全部出处信息。";
            d["复制出处信息"] = "把“关于 / 出处”窗口中的全部内容复制到剪贴板，包含软件名称、版本、作者、版权声明、使用许可、数据位置与运行方式。";
            d["取消"] = "关闭当前对话框，不保存本次修改。";
            d["浏览…"] = "打开文件选择对话框，浏览并选择所需文件，选择后自动回填对应输入框。";
            d["添加并生效"] = "校验填写内容后保存新菜单项，写入所选右键场景并立即生效；写入前自动备份，可在主窗口“撤销上次”中还原。";
            d["保存修改"] = "校验并保存当前修改，写入前自动备份并生成撤销记录；成功后关闭对话框。";
            d["完成"] = "关闭当前现场编辑窗口。不会撤销已执行的操作，所有更改都已写入并备份。";

            // 新建菜单页
            d["禁用所选"] = "禁用上方列表选中的“新建”菜单项：在当前用户注册表写入 LegacyDisable 标记（先自动备份），不删除文件关联，可随时用“恢复所选”还原。";
            d["恢复所选"] = "恢复当前选中的已禁用项：仅本工具写入且带有规则/备份的项可恢复；写入前会确认。";
            d["导出清单"] = "把当前所有有效禁用规则导出为 JSON 清单文件（只读导出，不修改注册表）。";

            // 发送到页
            d["删除所选"] = "把上方“发送到”列表选中的快捷方式移入本程序的隔离备份目录（先确认，不删除源程序）；之后可在下方“已移入隔离备份”中选中并还原。";
            d["还原所选"] = "把下方隔离备份列表中选中的快捷方式还原回当前用户的“发送到”文件夹，并刷新列表。";
            d["添加/修复编辑入口"] = "只在“发送到”子菜单中写入或修复本工具的“编辑菜单”快捷方式，使它重新出现在“发送到”列表中；写入前自动备份。";
            d["打开发送到文件夹"] = "用资源管理器打开当前用户的“发送到”文件夹（%APPDATA%\\Microsoft\\Windows\\SendTo），可手动查看或添加快捷方式。";

            // 打开方式页
            d["加载"] = "按扩展名输入框中的内容读取该扩展名的“打开方式”候选、当前默认程序和已移除记录（只读操作，不修改注册表）。";
            d["选择文件…"] = "浏览并选择一个文件，自动读取它的扩展名并加载该扩展名的“打开方式”列表。";
            d["移除所选"] = "从当前扩展名的“打开方式”候选列表中移除所选程序：只改当前用户候选列表，先确认并备份，不卸载软件；当前默认程序不能在这里移除。";
            d["还原已移除"] = "把下方已移除记录中选中的“打开方式”候选还原回当前扩展名的候选列表。";

            // 菜单分析器页
            d["选择文件夹…"] = "浏览并选择一个文件夹，立即分析文件夹图标和文件夹空白处右键菜单的来源。";
            d["开始分析"] = "按路径框中的文件或文件夹执行右键菜单来源分析：列出注册表来源、是否真实可见、解析到的文件路径以及是否失效。";
            d["打开文件位置"] = "在资源管理器中打开并选中当前分析结果对应的已存在文件；如果没有可定位的文件会给出提示。双击条目或右键也能打开/定位注册表。";

            // 已禁用项页
            d["撤销上次"] = "撤销本工具最近一次写入操作（删除、禁用、编辑、修复等），按撤销记录还原到操作前的状态；执行前会显示操作说明并确认。";

            // 自建菜单项页
            d["新增菜单项"] = "打开“添加菜单项”对话框：设置菜单显示名称、程序路径、图标、参数、生效的右键场景及显示条件，保存后写入并立即生效。";
            d["编辑"] = "用当前选中的自建菜单项打开编辑对话框，修改名称、图标、命令、生效场景或显示条件并保存；写入前自动备份。";
            d["删除"] = "删除当前选中的自建菜单项，并同步清理它在所有已选右键场景中的注册表位置；删除前会二次确认并自动备份，可在“备份与还原”页回滚。";

            // 备份与还原页
            d["立即备份"] = "立即创建一份全量备份：保存全部入口注册项、已禁用项键和自建项键的注册表快照与 .reg 导出文件，便于以后还原。";
            d["还原所选"] = "把选中的备份还原到当前用户注册表；还原前会自动再备份当前状态，还原后入口可能指向旧路径，可回“入口设置”点击修复入口。";
            d["打开备份目录"] = "用资源管理器打开本程序的备份目录，可查看、复制或移交备份文件。";
            d["导出规则包"] = "把已禁用规则、自建菜单项和新建菜单禁用规则导出为 JSON 规则包，便于在其他电脑或重装后导入。";
            d["导入规则包"] = "选择 JSON 规则包并导入本机当前用户：写入禁用规则、自建菜单项和新建菜单禁用；导入前自动备份，目标程序在本机不存在的自建项会跳过。";

            // 诊断与日志页
            d["重新检查"] = "立即重新运行环境与入口诊断（注册表权限、入口注册状态、发送到、数据目录、备份目录等），并刷新诊断报告。";
            d["一键修复入口"] = "对全部入口场景重新安装并把入口命令重新指向当前程序（写入前自动备份），完成后自动重新运行检查并刷新诊断报告。";
            d["打开日志目录"] = "用资源管理器打开本程序的日志目录，可查看运行记录与错误日志。";
            d["复制报告"] = "把当前诊断报告全文复制到剪贴板，便于粘贴反馈或留档。";

            // 现场编辑器
            d["全选可删"] = "勾选当前列表中所有可删除（未锁定）的菜单项，用于随后点击“批量禁用 (N)”一次性处理；系统项和锁定项不会被勾选。";
            d["清空勾选"] = "取消当前列表中所有菜单项的勾选，不修改任何菜单项。";
            d["批量禁用 (0)"] = "对当前已勾选的菜单项执行批量禁用：写入当前用户屏蔽规则并先自动备份，执行前会确认，可撤销。";
            d["打开文件位置"] = "在资源管理器中打开并选中当前条目解析到的来源文件；如果文件已不存在，会打开其最近的父目录并提示。";
            d["复制注册表路径"] = "把当前条目的注册表位置（例如 HKEY_CLASSES_ROOT\\CLSID\\...）复制到剪贴板，便于在注册表编辑器中查看。";
            d["复制命令"] = "把当前条目的启动命令行复制到剪贴板。";
            d["编辑名称/图标/命令"] = "打开静态菜单项编辑对话框，修改当前静态项的名称、图标或命令；仅允许编辑可安全修改的静态项，写入前自动备份并可撤销。";
            d["诊断与修复…"] = "打开“失效项诊断与修复”对话框：重新检测来源、打开注册表或文件位置、修复/重新指向、清理当前用户残留、屏蔽或忽略该失效/未知项；所有写入均可撤销。";
            d["复制全部详情"] = "把详情区中当前条目的完整信息（来源、注册表路径、命令、文件路径、风险原因等）复制到剪贴板。";
            d["＋ 添加菜单项"] = "在当前右键场景（当前文件、文件夹或“此电脑”等）打开添加对话框，创建新的自建菜单项并立即生效。";

            // 失效项诊断与修复对话框
            d["重新检测"] = "对当前条目重新执行来源解析与风险判定：读取注册表、CLSID/DelegateExecute 和文件状态，并立即刷新详情与各按钮的可用状态。";
            d["打开注册表位置"] = "用注册表编辑器打开并定位到当前条目的来源注册键（COM CLSID 键或静态项注册路径）。";
            d["打开文件/所在目录"] = "文件存在时在资源管理器中打开并选中它；文件已缺失时打开仍存在的最近一级父目录，便于确认残留或准备重新指向。";
            d["修复/重新指向…"] = "选择新的可执行文件或 DLL 重新指向：静态项只替换命令程序并保留原参数；Shell 扩展在当前用户 HKCU 写入 COM 覆盖项（DLL 写入 InprocServer32，EXE 写入 LocalServer32）。写入前备份、写入后校验，失败自动回滚，可撤销。";
            d["清理残留注册项…"] = "仅清理已确认失效项在当前用户可写范围（HKCU\\Software\\Classes）内的残留注册键；如果该项只在系统级 HKLM 注册，会拒绝清理并提示改用“屏蔽/隐藏”。清理前自动备份、可撤销。";
            d["屏蔽/隐藏此菜单项"] = "对当前菜单项写入当前用户屏蔽/负 CLSID 覆盖（写入前自动备份并使右键立即隐藏），不删除程序文件；可在“已禁用项”页恢复。";
            d["忽略/排除"] = "在忽略和取消忽略之间切换：忽略后该项不再标红、不计入失效/未知统计，并可在筛选“已忽略”中查看；记录保存在 data\\ignored_invalid.json，可随时取消忽略。";
            d["忽略/标记不再提示"] = "把当前条目标记为已忽略：不再标红、不计入失效/未知统计，但仍保留在列表中，可随时点击“取消忽略”恢复。";
            d["忽略/取消忽略"] = "在忽略和取消忽略之间切换：忽略后该项不再标红、不计入失效/未知统计，并可在筛选“已忽略”中查看；记录保存在 data\\ignored_invalid.json，可随时取消忽略。";
            d["取消忽略"] = "取消当前条目的忽略标记：重新按实际检测结果显示风险等级，并重新计入失效/未知统计。";
            d["关闭"] = "关闭当前对话框；已完成的修复、清理、屏蔽或忽略操作会保留，并已记录到撤销/备份中。";

            return d;
        }

        private static string Normalize(string text)
        {
            string t = (text ?? "").Trim();
            if (t.StartsWith("＋ ", StringComparison.Ordinal)) return t;
            return t;
        }

        public static string Describe(string buttonText)
        {
            string key = Normalize(buttonText);
            string tip;
            if (Texts.TryGetValue(key, out tip)) return tip;
            if (key.StartsWith("批量禁用 (", StringComparison.Ordinal))
                return "对当前已勾选的菜单项执行批量禁用：写入当前用户屏蔽规则并先自动备份，执行前会确认，可撤销。";
            if (key.StartsWith("切换", StringComparison.Ordinal))
                return "切换当前设置状态；所有写入前自动备份，可在主窗口撤销或恢复。";
            if (key.Length > 0)
                return "点击执行“" + key + "”。";
            return "点击执行此按钮。";
        }

        public static void Attach(Control control)
        {
            if (control == null) return;
            Attach(control, null);
        }

        public static void Attach(Control control, string tip)
        {
            if (control == null) return;
            string final = string.IsNullOrEmpty(tip) ? Describe(control.Text) : tip;
            Shared.SetToolTip(control, final);
            control.ParentChanged += delegate { EnsureDisabledHoverHost(control); };
            control.EnabledChanged += delegate { EnsureDisabledHoverHost(control); };
            EnsureDisabledHoverHost(control);
        }

        /// <summary>Windows 标准 ToolTip 不会给禁用控件弹提示；这里在父容器上兜底，鼠标扫过禁用按钮时手动显示。</summary>
        private static void EnsureDisabledHoverHost(Control control)
        {
            Control host = control == null ? null : control.Parent;
            if (host == null || DisabledHoverHosts.Contains(host)) return;
            DisabledHoverHosts.Add(host);
            host.MouseMove += delegate(object sender, MouseEventArgs e) { ShowDisabledTipIfAny(host, e.Location); };
            host.MouseLeave += delegate { HideDisabledTip(); };
        }

        private static void ShowDisabledTipIfAny(Control host, Point pt)
        {
            for (int i = 0; i < host.Controls.Count; i++)
            {
                Control c = host.Controls[i];
                Button b = c as Button;
                if (b == null || !b.Visible || b.Enabled || !b.Bounds.Contains(pt)) continue;
                string tip = Shared.GetToolTip(b) ?? "";
                if (tip.Length == 0) continue;
                if (_disabledShownTip == tip && _disabledShownHost == host) return;
                HideDisabledTip();
                Shared.Show(tip, host, new Point(Math.Min(b.Left, Math.Max(0, host.Width - 20)), Math.Min(b.Bottom + 2, host.Height - 4)), 20000);
                _disabledShownHost = host;
                _disabledShownTip = tip;
                return;
            }
            HideDisabledTip();
        }

        private static void HideDisabledTip()
        {
            if (_disabledShownHost != null)
            {
                try { Shared.Hide(_disabledShownHost); } catch { }
            }
            _disabledShownHost = null;
            _disabledShownTip = null;
        }

        public static string TipOf(Control control)
        {
            if (control == null) return "";
            return Shared.GetToolTip(control) ?? "";
        }
    }
}
