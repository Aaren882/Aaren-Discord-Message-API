using Components.Entity;

namespace Components;

public readonly record struct A3Result
{
	private readonly Arma3Payload Context { get; }
	public readonly bool IsSuccess { get; }
	public readonly int Code { get; }
	public readonly string? Message { get; }
	public readonly Exception? Exception { get; }

	public A3Result(Arma3Payload context, bool isSuccess, int code, string? message, Exception? exception = null)
	{
		Context = context;
		IsSuccess = isSuccess;
		Code = code;
		Message = message;
		Exception = exception;
	}

	public int Flush()
	{
		return Code;
	}
}
