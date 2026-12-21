namespace CompanyDocs.Application.Common;

public abstract class AppException(string message) : Exception(message);

/// <summary>404. Используется и когда объекта нет, и когда у пользователя нет к нему доступа (защита от IDOR).</summary>
public sealed class NotFoundException(string message = "Ресурс не найден.") : AppException(message);

/// <summary>403: пользователь известен, но политика не разрешает действие.</summary>
public sealed class ForbiddenException(string message = "Недостаточно прав для этого действия.") : AppException(message);

public sealed class ConflictException(string message) : AppException(message);

/// <summary>400: нарушено бизнес-правило.</summary>
public sealed class BadRequestException(string message) : AppException(message);

/// <summary>401: не удалось аутентифицировать.</summary>
public sealed class UnauthorizedException(string message = "Требуется вход в систему.") : AppException(message);
