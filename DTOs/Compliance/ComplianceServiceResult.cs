using System.Collections.Generic;

namespace MediAlert.DTOs.Compliance;

public sealed class ComplianceServiceResult<T>
{
	public bool Succeeded { get; init; }

	public T? Data { get; init; }

	public string? ErrorCode { get; init; }

	public string? ErrorMessage { get; init; }

	public int StatusCode { get; init; } = 200;

	public Dictionary<string, string[]>? ValidationErrors { get; init; }

	public static ComplianceServiceResult<T> Success(T data, int statusCode = 200)
	{
		return new ComplianceServiceResult<T>
		{
			Succeeded = true,
			Data = data,
			StatusCode = statusCode
		};
	}

	public static ComplianceServiceResult<T> Failure(string errorCode, string errorMessage, int statusCode = 400)
	{
		return new ComplianceServiceResult<T>
		{
			Succeeded = false,
			ErrorCode = errorCode,
			ErrorMessage = errorMessage,
			StatusCode = statusCode
		};
	}

	public static ComplianceServiceResult<T> ValidationFailure(Dictionary<string, string[]> errors, string errorMessage = "Validation failed.")
	{
		return new ComplianceServiceResult<T>
		{
			Succeeded = false,
			ErrorCode = "compliance_invalid_request",
			ErrorMessage = errorMessage,
			StatusCode = 422,
			ValidationErrors = errors
		};
	}
}
