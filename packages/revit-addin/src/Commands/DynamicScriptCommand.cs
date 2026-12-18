using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using Newtonsoft.Json.Linq;
using RevitMCP.Addin.Bridge;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.Commands
{
    /// <summary>
    /// Globals exposed inside dynamically executed C# scripts via Roslyn.
    /// </summary>
    public sealed class RevitScriptGlobals
    {
        public UIApplication uiApp { get; }
        public UIDocument uiDoc { get; }
        public Document doc { get; }
        public Application app { get; }
        public JObject args { get; }

        private readonly StringBuilder _output = new StringBuilder();

        public RevitScriptGlobals(UIApplication uiApplication, UIDocument uiDocument, JObject scriptArgs)
        {
            uiApp = uiApplication;
            uiDoc = uiDocument;
            doc = uiDocument.Document;
            app = uiApplication.Application;
            args = scriptArgs;
        }

        public void Print(object? message)
        {
            _output.AppendLine(message?.ToString() ?? "null");
        }

        public double MmToFeet(double mm) => RevitCompat.MmToFeet(mm);
        public double FeetToMm(double feet) => RevitCompat.FeetToMm(feet);

        internal string GetOutput() => _output.ToString();
    }

    /// <summary>
    /// Safe, opt-in Roslyn C# scripting escape hatch so AI agents (or HTL TOOL research scripts)
    /// can execute arbitrary Revit API logic directly on Revit 2022-2026.
    /// Disabled by default; must be explicitly toggled ON in the Revit Ribbon ("HTL TOOL -> AI Bridge").
    /// </summary>
    public static class DynamicScriptCommand
    {
        public static void Register(CommandRouter router)
        {
            router.Register("execute_csharp", ExecuteCSharp);
        }

        private static object ExecuteCSharp(CommandContext ctx)
        {
            if (!ctx.Settings.AllowDynamicScripts)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.PermissionDenied,
                    "Dynamic C# script execution is disabled for security. " +
                    "Enable it in Revit Ribbon: HTL TOOL -> AI Bridge (MCP) -> 'Cho phép Script'.");
            }

            UIDocument uiDoc = ctx.RequireUiDocument();
            Document doc = uiDoc.Document;

            string code = ctx.Params["code"]?.Value<string>()
                ?? throw new RevitCommandException(JsonRpcErrorCodes.InvalidParams, "Missing 'code' string.");
            string description = ctx.Params["description"]?.Value<string>() ?? "AI Dynamic C# Script";
            bool useTransaction = ctx.Params["useTransaction"]?.Value<bool>() ?? true;
            string transactionName = ctx.Params["transactionName"]?.Value<string>() ?? $"Revit MCP Script: {description}";
            JObject scriptArgs = ctx.Params["args"] as JObject ?? new JObject();

            if (ctx.Settings.ConfirmDynamicScripts)
            {
                string preview = code.Length > 1500 ? code.Substring(0, 1500) + "\n... [truncated]" : code;
                var td = new TaskDialog("HTL TOOL - Xác nhận chạy C# Script từ AI")
                {
                    MainInstruction = $"AI muốn thực thi đoạn mã C# trong Revit ({description})",
                    MainContent = $"Transaction: {(useTransaction ? transactionName : "Read-only / Manual")}\n\n{preview}",
                    CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                    DefaultButton = TaskDialogResult.No
                };

                if (td.Show() != TaskDialogResult.Yes)
                {
                    throw new RevitCommandException(
                        JsonRpcErrorCodes.PermissionDenied,
                        "User denied dynamic C# script execution in Revit confirmation dialog.");
                }
            }

            BridgeLogger.Info($"Executing dynamic C# script: {description}");

            var options = ScriptOptions.Default
                .AddReferences(
                    typeof(object).Assembly,
                    typeof(Enumerable).Assembly,
                    typeof(Document).Assembly,
                    typeof(UIApplication).Assembly,
                    typeof(JObject).Assembly,
                    typeof(RevitCompat).Assembly)
                .AddImports(
                    "System",
                    "System.Linq",
                    "System.Collections.Generic",
                    "Autodesk.Revit.DB",
                    "Autodesk.Revit.DB.Architecture",
                    "Autodesk.Revit.DB.Structure",
                    "Autodesk.Revit.UI",
                    "Newtonsoft.Json.Linq",
                    "RevitMCP.Addin.Core");

            var globals = new RevitScriptGlobals(ctx.UiApp, uiDoc, scriptArgs);
            object? returnValue;

            try
            {
                if (useTransaction)
                {
                    using (var tx = new Transaction(doc, transactionName))
                    {
                        tx.Start();
                        returnValue = CSharpScript
                            .EvaluateAsync<object>(code, options, globals, typeof(RevitScriptGlobals))
                            .GetAwaiter()
                            .GetResult();
                        tx.Commit();
                    }
                }
                else
                {
                    returnValue = CSharpScript
                        .EvaluateAsync<object>(code, options, globals, typeof(RevitScriptGlobals))
                        .GetAwaiter()
                        .GetResult();
                }
            }
            catch (CompilationErrorException cex)
            {
                throw new RevitCommandException(
                    JsonRpcErrorCodes.InvalidParams,
                    "C# script compilation failed: " + string.Join("; ", cex.Diagnostics.Select(d => d.ToString())),
                    new { diagnostics = cex.Diagnostics.Select(d => d.ToString()).ToList() });
            }

            return new
            {
                ok = true,
                description,
                usedTransaction = useTransaction,
                output = globals.GetOutput(),
                result = NormalizeScriptResult(returnValue)
            };
        }

        private static object? NormalizeScriptResult(object? value)
        {
            if (value == null) return null;
            if (value is string || value is bool || value is int || value is long || value is double || value is float || value is decimal)
                return value;
            if (value is ElementId eid)
                return eid.GetIdValue();
            if (value is XYZ pt)
                return RevitCompat.SerializePointMm(pt);

            try
            {
                // Verify JSON serializability so Revit native objects don't crash serializer
                return JToken.FromObject(value);
            }
            catch
            {
                return value.ToString();
            }
        }
    }
}
