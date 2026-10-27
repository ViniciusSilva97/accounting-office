namespace AccountingOffice.Domain.Common;

public class DomainException(string message) : Exception(message);

public sealed class DomainValidationException(string message) : DomainException(message);

public sealed class DomainAuthorizationException(string message) : DomainException(message);

public sealed class DomainNotFoundException(string message) : DomainException(message);

public sealed class DomainConflictException(string message) : DomainException(message);

