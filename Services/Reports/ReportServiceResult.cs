namespace MediAlert.Services.Reports;

public sealed class ReportServiceResult<T>
{
	public bool Succeeded { get; init; }

	public T? Data { get; init; }

	public string? ErrorCode { get; init; }

	public string? ErrorMessage { get; init; }

	public int StatusCode { get; init; } = 200;

	public static ReportServiceResult<T> Success(T data, int statusCode = 200)
	{
		return new ReportServiceResult<T>
		{
			Succeeded = true,
			Data = data,
			StatusCode = statusCode
		};
	}

	public static ReportServiceResult<T> Failure(string errorCode, string errorMessage, int statusCode = 400)
	{
		return new ReportServiceResult<T>
		{
			Succeeded = false,
			ErrorCode = errorCode,
			ErrorMessage = errorMessage,
			StatusCode = statusCode
		};
	}
}
