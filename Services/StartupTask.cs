using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace HUDNote.Services
{
    /// <summary>
    /// 开机自启：一次授权创建「以最高权限运行」的登录触发计划任务，替代 HKCU\...\Run。
    ///
    /// Run 键拉起来的进程永远是普通权限令牌，PresentMon 开不了 ETW 会话，
    /// 于是程序只能每次开机自己 RestartElevated("runas") 弹一次 UAC。
    /// 任务计划程序不一样：任务由 SYSTEM 服务按「以最高权限运行」直接给完整令牌，
    /// 不经过 ShellExecute 的同意提示，所以开机既不用点确认，帧数也照常采。
    ///
    /// 创建 / 删除 HIGHEST 任务需要管理员，所以开启（以及必要时关闭）只弹一次 UAC；
    /// 之后每次开机、升级重指、日常开关都不再提权。
    /// 任务主体与登录触发器都锁定当前用户，绝不写成 SYSTEM，
    /// 否则 %APPDATA%\HUDNote 配置、托盘图标、白名单会全跑到另一个会话里。
    ///
    /// 通过 Schedule.Service 的后期绑定 COM 调用，不引入 TaskScheduler.interop 依赖，
    /// 也不拼 schtasks 命令行（exe 路径含空格和中文时引号解析太容易出错）。
    /// </summary>
    public static class StartupTask
    {
        public const string TaskName = "HUDNote Auto Start";
        private const string TaskDescription = "HUDNote 开机自启（一次授权，最高权限运行，免 UAC 弹窗）";
        private const string LaunchArgs = "--startup --task-launch";

        // Task Scheduler 2.0 常量
        private const int TASK_CREATE_OR_UPDATE = 6;
        private const int TASK_LOGON_INTERACTIVE_TOKEN = 3;
        private const int TASK_RUNLEVEL_HIGHEST = 1;
        private const int TASK_TRIGGER_LOGON = 9;
        private const int TASK_ACTION_EXEC = 0;
        private const int TASK_INSTANCES_IGNORE_NEW = 2;

        /// <summary>提权回调参数：提权实例建完任务就退出，不进正常启动流程。</summary>
        public const string EnableSwitch = "--startup-task-enable";
        public const string DisableSwitch = "--startup-task-disable";

        /// <summary>最近一次注册 / 删除失败的原因，供日志与探针定位。</summary>
        public static string LastError = "";

        private static string Describe(Exception ex)
        {
            if (ex == null) return "";
            string s = ex.GetType().Name + "：" + ex.Message;
            if (ex.InnerException != null) s += " / " + ex.InnerException.GetType().Name + "：" + ex.InnerException.Message;
            return s;
        }

        private static dynamic ConnectScheduler()
        {
            Type comType = Type.GetTypeFromProgID("Schedule.Service");
            if (comType == null) return null;
            dynamic scheduler = Activator.CreateInstance(comType);
            scheduler.Connect();
            return scheduler;
        }

        /// <summary>Task Scheduler COM 组件是否可用（诊断用）。</summary>
        public static bool ComAvailable()
        {
            return Type.GetTypeFromProgID("Schedule.Service") != null;
        }

        /// <summary>诊断：把已存在任务的 Enabled 与 Actions 逐项读出来，定位读取失败点。</summary>
        public static string DiagnoseExisting()
        {
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) return "COM 不可用";
                dynamic task = scheduler.GetFolder("\\").GetTask(TaskName);
                if (task == null) return "无任务";

                string enabled;
                try { enabled = Convert.ToString(task.Enabled); }
                catch (Exception ex) { enabled = "读 Enabled 失败：" + Describe(ex); }

                string actions;
                try
                {
                    dynamic acts = task.Definition.Actions;
                    int n = Convert.ToInt32(acts.Count);
                    actions = "count=" + n;
                    for (int i = 1; i <= n; i++)
                    {
                        dynamic a = acts.Item(i);
                        actions += " | item" + i + "=" + (Convert.ToString(a.Path) ?? "");
                    }
                }
                catch (Exception ex) { actions = "读 Actions 失败：" + Describe(ex); }

                return "Enabled=" + enabled + "；Actions " + actions;
            }
            catch (Exception ex) { return "FAIL：" + Describe(ex); }
        }

        /// <summary>任务存在且启用，且运行的就是当前这份 exe。</summary>
        public static bool IsEnabled()
        {
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) return false;
                dynamic task = scheduler.GetFolder("\\").GetTask(TaskName);
                if (task == null) return false;
                if (!Convert.ToBoolean(task.Enabled)) return false;
                string path = FirstExecPath(task);
                return path.Length > 0 && SameExe(path, SelfPath());
            }
            catch (Exception) { return false; }
        }

        /// <summary>只看任务在不在，不比对路径（用于删除后的等待）。</summary>
        public static bool Exists()
        {
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) return false;
                return scheduler.GetFolder("\\").GetTask(TaskName) != null;
            }
            catch (Exception) { return false; }
        }

        /// <summary>读出任务里登记的可执行文件路径，供诊断和升级重指比对。</summary>
        public static string RegisteredPath()
        {
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) return "";
                return FirstExecPath(scheduler.GetFolder("\\").GetTask(TaskName));
            }
            catch (Exception ex) { LastError = "RegisteredPath: " + Describe(ex); return ""; }
        }

        private static string FirstExecPath(dynamic task)
        {
            if (task == null) return "";
            // GetTask 返回的是 IRegisteredTask：它只有 Enabled/State/Definition 等属性，
            // 动作列表挂在 Definition（ITaskDefinition）下，直接读 task.Actions 会绑不到。
            dynamic def = task.Definition;
            if (def == null) return "";
            dynamic actions = def.Actions;
            if (actions == null) return "";
            int count = Convert.ToInt32(actions.Count);
            for (int i = 1; i <= count; i++)
            {
                dynamic action = actions.Item(i);
                if (action == null) continue;
                string path = Convert.ToString(action.Path) ?? "";
                if (path.Length > 0) return path;
            }
            return "";
        }

        /// <summary>
        /// 创建或更新任务。必须在管理员权限下调用，通常由 --startup-task-enable 接力进来。
        /// 成功后顺手清掉旧 Run 值，避免 Run + 计划任务双开抢单实例互斥体。
        /// </summary>
        public static bool CreateOrUpdate()
        {
            LastError = "";
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) { LastError = "Schedule.Service COM 不可用"; return false; }
                dynamic root = scheduler.GetFolder("\\");

                string user = WindowsIdentity.GetCurrent().Name;
                dynamic def = BuildDefinition(scheduler, user);

                root.RegisterTaskDefinition(TaskName, def, TASK_CREATE_OR_UPDATE,
                                            user, null, TASK_LOGON_INTERACTIVE_TOKEN, null);
                StartupHelper.Disable();
                return true;
            }
            catch (Exception ex) { LastError = Describe(ex); return false; }
        }

        private static dynamic BuildDefinition(dynamic scheduler, string user)
        {
            dynamic def = scheduler.NewTask(0);
            def.RegistrationInfo.Description = TaskDescription;

            dynamic settings = def.Settings;
            settings.Enabled = true;
            settings.StartWhenAvailable = true;
            settings.DisallowStartIfOnBatteries = false;
            settings.StopIfGoingOnBatteries = false;
            settings.ExecutionTimeLimit = "PT0S";              // 常驻程序，不设超时
            settings.MultipleInstances = TASK_INSTANCES_IGNORE_NEW;

            dynamic trigger = def.Triggers.Create(TASK_TRIGGER_LOGON);
            trigger.Enabled = true;
            trigger.UserId = user;

            dynamic action = def.Actions.Create(TASK_ACTION_EXEC);
            action.Path = SelfPath();
            action.Arguments = LaunchArgs;

            dynamic principal = def.Principal;
            principal.UserId = user;
            principal.LogonType = TASK_LOGON_INTERACTIVE_TOKEN; // 仅用户登录时运行，无需存密码
            principal.RunLevel = TASK_RUNLEVEL_HIGHEST;         // 完整管理员令牌，开机不弹 UAC
            return def;
        }

        /// <summary>诊断：把 TaskDefinition 完整构造一遍但不注册，验证 COM 后期绑定，不写系统。</summary>
        public static string DryRunDefinition()
        {
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) return "COM 不可用";
                string user = WindowsIdentity.GetCurrent().Name;
                dynamic def = BuildDefinition(scheduler, user);
                string path = Convert.ToString(def.Actions.Item(1).Path) ?? "";
                string subject = Convert.ToString(def.Principal.UserId) ?? "";
                return "OK（未注册）；exe=" + path + "；主体=" + subject;
            }
            catch (Exception ex) { return "FAIL：" + Describe(ex); }
        }

        /// <summary>
        /// 诊断：以普通权限注册一条同名同构、但降为 Limited 的临时任务并立刻删掉，
        /// 用来验证 RegisterTaskDefinition 的 COM 调用本身是否通。不碰正式任务。
        /// </summary>
        public static string ProbeRegisterAndDelete()
        {
            const string probeName = "HUDNote Probe Temp";
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) return "COM 不可用";
                dynamic root = scheduler.GetFolder("\\");
                string user = WindowsIdentity.GetCurrent().Name;

                try { root.DeleteTask(probeName, false); } catch (Exception) { }

                dynamic def = BuildDefinition(scheduler, user);
                def.Principal.RunLevel = 0; // TASK_RUNLEVEL_LUA：普通权限只允许建非最高权限任务

                root.RegisterTaskDefinition(probeName, def, TASK_CREATE_OR_UPDATE,
                                            user, null, TASK_LOGON_INTERACTIVE_TOKEN, null);
                root.DeleteTask(probeName, false);
                return "OK（临时任务已建并删除）";
            }
            catch (Exception ex)
            {
                try
                {
                    dynamic s2 = ConnectScheduler();
                    if (s2 != null) s2.GetFolder("\\").DeleteTask(probeName, false);
                }
                catch (Exception) { }
                return "FAIL：" + Describe(ex);
            }
        }

        /// <summary>
        /// 删除计划任务并清理旧 Run 值。HIGHEST 任务普通权限可能删不掉，
        /// 静默尝试失败后再提权一次（只在用户主动关闭自启时发生，绝不在开机流程里提权）。
        /// </summary>
        public static bool Disable()
        {
            StartupHelper.Disable();
            if (DeleteTask()) return true;
            if (!PrivilegeHelper.IsElevated && WaitForElevatedSwitch(DisableSwitch))
                return !Exists();
            return false;
        }

        private static bool DeleteTask()
        {
            LastError = "";
            try
            {
                dynamic scheduler = ConnectScheduler();
                if (scheduler == null) { LastError = "Schedule.Service COM 不可用"; return false; }
                if (!Exists()) return true;
                scheduler.GetFolder("\\").DeleteTask(TaskName, false);
                return !Exists();
            }
            catch (Exception ex) { LastError = Describe(ex); return false; }
        }

        /// <summary>统一入口：勾选 = 一次授权建任务，取消 = 删任务。</summary>
        public static bool Apply(bool want)
        {
            return want ? Enable() : Disable();
        }

        private static bool Enable()
        {
            if (IsEnabled())
            {
                StartupHelper.Disable();
                return true;
            }
            if (PrivilegeHelper.IsElevated)
                return CreateOrUpdate() && IsEnabled();
            return WaitForElevatedSwitch(EnableSwitch) && IsEnabled();
        }

        /// <summary>
        /// 弹一次 UAC 让提权实例去建 / 删任务，主实例轮询结果。
        /// RestartElevated 返回非 null 说明用户点了「否」或启动失败，立即结束，不空等。
        /// </summary>
        private static bool WaitForElevatedSwitch(string sw)
        {
            string err = PrivilegeHelper.RestartElevated(sw + " --elevated-attempt");
            if (err != null) return false;

            for (int i = 0; i < 48; i++)
            {
                bool done = sw == EnableSwitch ? IsEnabled() : !Exists();
                if (done)
                {
                    if (sw == EnableSwitch) StartupHelper.Disable();
                    return true;
                }
                Thread.Sleep(250);
            }
            return false;
        }

        /// <summary>
        /// 升级换了版本目录后，任务里的旧路径要重指到当前 exe。
        /// 只在任务已存在时才动，绝不替用户新开自启；失败保持沉默，
        /// 绝不在启动阶段弹 UAC（否则又回到每次开机点确认）。
        /// </summary>
        public static bool RepointIfNeeded()
        {
            LastError = "";
            try
            {
                string recorded = RegisteredPath();
                // 任务不存在时 GetTask 会抛异常，这不是"重指失败"，清掉错误免得上层误报日志
                if (recorded.Length == 0) { LastError = ""; return false; }
                string self = SelfPath();
                if (SameExe(recorded, self))
                {
                    if (StartupHelper.IsEnabled) StartupHelper.Disable();
                    return false;
                }
                if (CreateOrUpdate()) return true;
                return false;
            }
            catch (Exception) { return false; }
        }

        private static string SelfPath()
        {
            try { return Process.GetCurrentProcess().MainModule.FileName ?? ""; }
            catch (Exception) { return ""; }
        }

        private static bool SameExe(string a, string b)
        {
            if (a.Length == 0 || b.Length == 0) return false;
            try
            {
                return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
                                     StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
