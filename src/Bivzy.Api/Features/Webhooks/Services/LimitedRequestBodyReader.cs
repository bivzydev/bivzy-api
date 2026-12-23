namespace Bivzy.Api.Features.Webhooks.Services;

public static class LimitedRequestBodyReader
{
    public static async Task<byte[]?> ReadAsync(
        Stream body,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);

        await using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        while (true)
        {
            var remainingWithSentinel = maximumBytes - (int)buffer.Length + 1;
            var read = await body.ReadAsync(
                chunk.AsMemory(0, Math.Min(chunk.Length, remainingWithSentinel)),
                cancellationToken);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > maximumBytes)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
    }
}
