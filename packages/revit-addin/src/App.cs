using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.UI;
using RevitMCP.Addin.Bridge;
using RevitMCP.Addin.Commands;
using RevitMCP.Addin.Core;
using RevitMCP.Addin.UI;

namespace RevitMCP.Addin
{
    /// <summary>
    /// Entry point for HTL TOOL - Universal AI Bridge (Revit MCP) for Autodesk Revit 2022-2026.
    /// Integrates directly into the shared "HTL TOOL" Ribbon Tab alongside HTL TOOL panels (e.g., Ramp Dốc).
    /// </summary>
    public sealed class App : IExternalApplication
    {
        public const string RibbonTabName = "HTL TOOL";
        public const string BridgePanelName = "AI Bridge (MCP)";

        public static BridgeSettings? Settings { get; private set; }
        public static RevitEventDispatcher? Dispatcher { get; private set; }
        public static CommandRouter? Router { get; private set; }
        public static TcpBridgeServer? BridgeServer { get; private set; }

        private static string? _addinDir;

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                _addinDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

                Settings = BridgeSettings.Load();
                Dispatcher = new RevitEventDispatcher();
                Dispatcher.Initialize();

                Router = new CommandRouter();
                RegisterBuiltInCommands(Router);

                BridgeServer = new TcpBridgeServer(Dispatcher, Router, Settings);
                if (Settings.AutoStart)
                {
                    try
                    {
                        BridgeServer.Start();
                    }
                    catch (Exception ex)
                    {
                        BridgeLogger.Error($"Auto-start failed on port {Settings.Port}: {ex.Message}");
                    }
                }

                BuildRibbon(application);
                BridgeLogger.Info($"HTL TOOL - Revit MCP Bridge initialized ({Router.GetRegisteredMethods().Count} commands registered).");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                BridgeLogger.Error($"Startup failure: {ex}");
                TaskDialog.Show("Lỗi khởi tạo HTL TOOL - AI Bridge (MCP)", ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            try
            {
                BridgeServer?.Dispose();
                AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve;
            }
            catch
            {
                // Ensure clean Revit shutdown
            }
            return Result.Succeeded;
        }

        private static void RegisterBuiltInCommands(CommandRouter router)
        {
            DocumentQueryCommands.Register(router);
            ParameterAuditCommands.Register(router);
            ModelingCommands.Register(router);
            ModifyCommands.Register(router);
            ViewSheetCommands.Register(router);
            DynamicScriptCommand.Register(router);
        }

        private static void BuildRibbon(UIControlledApplication application)
        {
            EnsureRibbonTab(application, RibbonTabName);
            RibbonPanel panel = GetOrCreatePanel(application, RibbonTabName, BridgePanelName);
            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            var toggleBtn = new PushButtonData(
                name: "HTL_MCP_ToggleBridge",
                text: "Bật / Tắt\nAI Bridge",
                assemblyName: assemblyPath,
                className: typeof(ToggleBridgeCommand).FullName)
            {
                ToolTip = "Bật hoặc tắt cầu nối TCP MCP để kết nối Antigravity, Claude, ChatGPT, Cursor vào Revit.",
                LongDescription = "Mặc định cầu nối tự bật trên 127.0.0.1:48884. Mọi lệnh từ AI đều được thực thi an toàn trên luồng chính của Revit và có thể Ctrl+Z.",
                LargeImage = IconFactory.CreateBridgeIcon(32, active: true),
                Image = IconFactory.CreateBridgeIcon(16, active: true)
            };

            var statusBtn = new PushButtonData(
                name: "HTL_MCP_StatusPanel",
                text: "Bảng Điều\nKhiển & Log",
                assemblyName: assemblyPath,
                className: typeof(OpenStatusWindowCommand).FullName)
            {
                ToolTip = "Mở bảng trạng thái, xem nhật ký lệnh AI theo thời gian thực, chỉnh cổng TCP/bảo mật và copy cấu hình MCP.",
                LargeImage = IconFactory.CreateConsoleIcon(32),
                Image = IconFactory.CreateConsoleIcon(16)
            };

            var scriptBtn = new PushButtonData(
                name: "HTL_MCP_ToggleScripts",
                text: "Cho phép\nC# Script",
                assemblyName: assemblyPath,
                className: typeof(ToggleScriptsCommand).FullName)
            {
                ToolTip = "Bật/tắt quyền cho phép AI thực thi mã C# động (Roslyn) — hữu ích khi nghiên cứu mở rộng HTL TOOL.",
                LongDescription = "Mặc định TẮT vì lý do bảo mật. Khi bật, Revit vẫn hiện hộp thoại xác nhận trước mỗi đoạn mã AI gửi xuống.",
                LargeImage = IconFactory.CreateScriptShieldIcon(32),
                Image = IconFactory.CreateScriptShieldIcon(16)
            };

            panel.AddItem(toggleBtn);
            panel.AddItem(statusBtn);
            panel.AddItem(scriptBtn);
        }

        private static void EnsureRibbonTab(UIControlledApplication application, string tabName)
        {
            try { application.CreateRibbonTab(tabName); }
            catch { /* Tab HTL TOOL already created by HTL_TOOL.addin or another module */ }
        }

        private static RibbonPanel GetOrCreatePanel(UIControlledApplication application, string tabName, string panelName)
        {
            return application
                .GetRibbonPanels(tabName)
                .FirstOrDefault(p => string.Equals(p.Name, panelName, StringComparison.OrdinalIgnoreCase))
                ?? application.CreateRibbonPanel(tabName, panelName);
        }

        private static Assembly? OnAssemblyResolve(object? sender, ResolveEventArgs args)
        {
            if (string.IsNullOrEmpty(_addinDir)) return null;
            try
            {
                string simpleName = new AssemblyName(args.Name).Name ?? string.Empty;
                if (string.IsNullOrEmpty(simpleName)) return null;

                string candidate = Path.Combine(_addinDir, simpleName + ".dll");
                if (File.Exists(candidate))
                {
                    return Assembly.LoadFrom(candidate);
                }
            }
            catch
            {
                // Fall back to default CLR loader
            }
            return null;
        }
    }
}
