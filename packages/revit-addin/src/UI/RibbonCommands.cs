using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.UI
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ToggleBridgeCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (App.BridgeServer == null)
                {
                    TaskDialog.Show("HTL TOOL - AI Bridge", "Bridge chưa được khởi tạo.");
                    return Result.Failed;
                }

                if (App.BridgeServer.IsRunning)
                {
                    App.BridgeServer.Stop();
                    TaskDialog.Show(
                        "HTL TOOL - AI Bridge",
                        "Đã DỪNG Revit MCP Bridge.\nCác AI client sẽ không thể gửi lệnh vào Revit cho đến khi bật lại.");
                }
                else
                {
                    App.BridgeServer.Start();
                    TaskDialog.Show(
                        "HTL TOOL - AI Bridge",
                        $"Đã BẬT Revit MCP Bridge tại tcp://{App.BridgeServer.Endpoint}.\n" +
                        "Sẵn sàng kết nối với Antigravity, Claude, ChatGPT, Cursor hoặc bất kỳ MCP client nào.");
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class OpenStatusWindowCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (App.BridgeServer == null || App.Settings == null)
                {
                    TaskDialog.Show("HTL TOOL - AI Bridge", "Bridge chưa được khởi tạo.");
                    return Result.Failed;
                }

                var win = new StatusLogWindow(App.BridgeServer, App.Settings);
                win.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ToggleScriptsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (App.Settings == null) return Result.Failed;

                App.Settings.AllowDynamicScripts = !App.Settings.AllowDynamicScripts;
                App.Settings.Save();

                string stateText = App.Settings.AllowDynamicScripts
                    ? "ĐÃ BẬT (Cho phép AI chạy C# Script động qua revit_execute_csharp)\n" +
                      "Chế độ xác nhận từng lệnh: " + (App.Settings.ConfirmDynamicScripts ? "BẬT (An toàn)" : "TẮT")
                    : "ĐÃ TẮT (Chặn AI chạy C# Script động — chỉ cho phép các công cụ tiêu chuẩn)";

                BridgeLogger.Info($"Dynamic C# Scripts toggled: {App.Settings.AllowDynamicScripts}");
                TaskDialog.Show("HTL TOOL - Cài đặt C# Script Động", stateText);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
