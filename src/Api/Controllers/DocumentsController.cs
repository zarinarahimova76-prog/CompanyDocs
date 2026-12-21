using CompanyDocs.Api.Extensions;
using CompanyDocs.Api.Models;
using CompanyDocs.Application.Common;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace CompanyDocs.Api.Controllers;

[ApiController]
[Route("api/documents")]
public sealed class DocumentsController(IDocumentService documents) : ControllerBase
{
    /// <summary>Загрузка и отправка документа. Права на выбранный способ распространения проверяются на сервере.</summary>
    [HttpPost, Consumes("multipart/form-data")]
    [RequestSizeLimit(ApiServiceExtensions.UploadRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ApiServiceExtensions.UploadRequestLimit)]
    public async Task<ActionResult<DocumentDetailsDto>> Upload([FromForm] UploadDocumentForm form, CancellationToken ct)
    {
        var command = form.ToCommand();
        await using var _ = command.FileContent;
        var created = await documents.CreateAsync(command, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet("received")]
    public async Task<PagedResult<DocumentSummaryDto>> Received([FromQuery] DocumentListQuery query, CancellationToken ct) =>
        await documents.ListReceivedAsync(query, ct);

    [HttpGet("sent")]
    public async Task<PagedResult<DocumentSummaryDto>> Sent([FromQuery] DocumentListQuery query, CancellationToken ct) =>
        await documents.ListSentAsync(query, ct);

    /// <summary>Карточка документа. Получатель при первом открытии получает статус Viewed.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<DocumentDetailsDto>> Get(int id, CancellationToken ct) => await documents.GetAsync(id, ct);

    [HttpPost("{id:int}/recipients")]
    public async Task<ActionResult<IReadOnlyList<RecipientDto>>> AddRecipients(int id, RecipientSelection selection, CancellationToken ct) =>
        Ok(await documents.AddRecipientsAsync(id, selection, ct));

    [HttpDelete("{id:int}/recipients/{userId:int}")]
    public async Task<IActionResult> RevokeRecipient(int id, int userId, CancellationToken ct)
    {
        await documents.RevokeRecipientAsync(id, userId, ct);
        return NoContent();
    }

    /// <summary>Скачивание. Доступ проверяется при каждом запросе; публичных ссылок на файлы нет.</summary>
    [HttpGet("{id:int}/download")]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        var file = await documents.DownloadAsync(id, ct);
        return File(file.Content, file.ContentType, file.FileName); // Content-Disposition: attachment
    }

    [HttpPost("{id:int}/acknowledge")]
    public async Task<IActionResult> Acknowledge(int id, CancellationToken ct)
    {
        await documents.AcknowledgeAsync(id, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await documents.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>История действий по документу (только для отправителя).</summary>
    [HttpGet("{id:int}/history")]
    public async Task<PagedResult<AuditLogDto>> History(int id, [FromQuery] PageQuery query, CancellationToken ct) =>
        await documents.GetHistoryAsync(id, query, ct);

    [HttpGet("{id:int}/comments")]
    public async Task<IReadOnlyList<CommentDto>> Comments(int id, CancellationToken ct) => await documents.GetCommentsAsync(id, ct);

    [HttpPost("{id:int}/comments")]
    public async Task<ActionResult<CommentDto>> AddComment(int id, AddCommentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await documents.AddCommentAsync(id, request, ct));
}

[ApiController]
[Route("api/audit")]
public sealed class AuditController(IDocumentService documents) : ControllerBase
{
    /// <summary>Сводный журнал действий по документам, отправленным текущим пользователем (фильтры, поиск, пагинация).</summary>
    [HttpGet]
    public async Task<PagedResult<AuditEntryDto>> List([FromQuery] AuditQuery query, CancellationToken ct) =>
        await documents.ListAuditAsync(query, ct);
}
