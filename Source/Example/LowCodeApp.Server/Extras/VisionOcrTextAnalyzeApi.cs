using Codeer.LowCode.Blazor;
using Codeer.LowCode.Blazor.Extras.Designs;
using Codeer.LowCode.Blazor.Extras.Fields;
using Codeer.LowCode.Blazor.Extras.Server.AI;
using Codeer.LowCode.Blazor.Extras.Server.Api;
using Codeer.LowCode.Blazor.Extras.Server.AuditLog;

namespace LowCodeApp.Server.Extras
{
    /// <summary>
    /// AI 文書解析 (AITextAnalyzerField) の受け口。Extras の <see cref="AITextAnalyzeApi"/> にそのまま渡す。
    /// ファイルの解析で Azure Document Intelligence を設定していないときだけ、Azure OpenAI で文字起こし (<see cref="OpenAIVisionOcr"/>) してから、
    /// 文章の解析 (項目の抽出) に渡す。Document Intelligence を設定すればそちらが使われる。
    /// </summary>
    public sealed class VisionOcrTextAnalyzeApi : IExtrasApiHandler
    {
        readonly AISettings _settings;
        readonly AITextAnalyzeService _service;
        readonly AITextAnalyzeApi _inner;

        public VisionOcrTextAnalyzeApi(AISettings settings)
        {
            _settings = settings;
            _service = new AITextAnalyzeService(settings);
            _inner = new AITextAnalyzeApi(_service);
        }

        public string Feature => _inner.Feature;

        public AuditCategory GetAuditCategory(string action) => _inner.GetAuditCategory(action);

        public async Task<object?> ExecuteAsync(string action, string payload, ExtrasApiContext context)
        {
            var useVision = action == AITextAnalyzeApiNames.AnalyzeFile
                && string.IsNullOrWhiteSpace(_settings.DocumentAnalysisEndPoint)
                && OpenAIVisionOcr.IsAvailable(_settings);
            if (!useVision) return await _inner.ExecuteAsync(action, payload, context);

            var request = ExtrasApi.ReadPayload<AITextAnalyzeFileRequest>(payload);
            //文字起こしの前に、フィールドがあること・今のユーザーが読めること・受け付けるファイルであることを確かめる (通らなければ Extras の受け口が断る)
            var module = context.DesignData.Modules.Find(request.ModuleName);
            if (module?.Fields.FirstOrDefault(e => e.Name == request.FieldName) is not AITextAnalyzerFieldDesign design
                || !design.IsAllowedFileName(module, request.FileName)
                || !OpenAIVisionOcr.IsSupported(request.FileName))
                return await _inner.ExecuteAsync(action, payload, context);
            await context.ModuleDataIO.AuthorizationChecker.CheckFieldUserReadAsync(request.ModuleName, request.FieldName);

            try
            {
                var text = await OpenAIVisionOcr.ReadAsync(_settings, request.FileName, request.Content, CancellationToken.None);
                return await _service.AnalyzeTextAsync(context.ModuleDataIO, context.DesignData.Modules, request.ModuleName, request.FieldName, text);
            }
            catch (LowCodeException)
            {
                throw;
            }
            catch (Exception e)
            {
                //モデル側・ネットワークの失敗の生の文言は返さない (ログには型だけ残す)
                context.Logger?.LogWarning("AI analysis (file) failed: {Module}.{Field} {Error}", request.ModuleName, request.FieldName, e.GetType().Name);
                throw new Exception("AI analysis failed. Retrying may succeed.");
            }
        }
    }
}
