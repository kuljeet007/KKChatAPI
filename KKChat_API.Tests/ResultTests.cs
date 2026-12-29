using KKChat_API.Models.Common;

namespace KKChat_API.Tests;

public sealed class ResultTests
{
    [Fact]
    public void Success_Result_Matches_Success_Branch()
    {
        var result = Result<string>.Success("kkchat");
        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);

        var output = result.Match(v => v.ToUpperInvariant(), err => err.Code);
        Assert.Equal("KKCHAT", output);
    }

    [Fact]
    public void Failure_Result_Matches_Failure_Branch()
    {
        var error = ApiError.NotFound("CHAT_NOT_FOUND", "Conversation not found.");
        var result = Result<string>.Failure(error);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, result.Error?.Kind);

        var output = result.Match(v => v, err => err.Code);
        Assert.Equal("CHAT_NOT_FOUND", output);
    }

    [Fact]
    public void ApiError_Factory_Maps_Status_Kinds_Correctly()
    {
        Assert.Equal(ErrorKind.BadRequest, ApiError.BadRequest("BAD", "msg").Kind);
        Assert.Equal(ErrorKind.Unauthorized, ApiError.Unauthorized("UNAUTH", "msg").Kind);
        Assert.Equal(ErrorKind.Forbidden, ApiError.Forbidden("FORB", "msg").Kind);
        Assert.Equal(ErrorKind.Conflict, ApiError.Conflict("CONF", "msg").Kind);
        Assert.Equal(ErrorKind.TooManyRequests, ApiError.TooManyRequests("RATE", "msg").Kind);
        Assert.Equal(ErrorKind.Internal, ApiError.Internal("ERR", "msg").Kind);
    }
}
