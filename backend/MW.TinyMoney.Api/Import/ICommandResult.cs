namespace MW.TinyMoney.Api.Import;

public interface ICommandResult<TResultType>
{
}

public class InvalidInputResult<TReturnType> : ICommandResult<TReturnType>
{
    public InvalidInputResult(string reason)
    {
        Reason = reason;
    }

    public string Reason { get; }
}

public class CommandSuccess<TReturnType> : ICommandResult<TReturnType>
{
    public CommandSuccess(TReturnType result)
    {
        Result = result;
    }

    public TReturnType Result { get; }
}

public class CommandFailure<TReturnType> : ICommandResult<TReturnType>
{
    public CommandFailure(string reason)
    {
        Reason = reason;
    }

    public string Reason { get; }
}
