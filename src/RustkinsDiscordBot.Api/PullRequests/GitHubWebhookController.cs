using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RustkinsDiscordBot.Application.PullRequests;
using RustkinsDiscordBot.Infrastructure.PullRequests;

namespace RustkinsDiscordBot.Api.PullRequests;

[ApiController]
[AllowAnonymous]
[Route("webhooks/github")]
public sealed class GitHubWebhookController(
    IOptions<GitHubOptions> options,
    IPullRequestStore store
) : ControllerBase
{
    private const int MaxBodyBytes = 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (Request.ContentLength > MaxBodyBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        using var body = new MemoryStream();
        await Request.Body.CopyToAsync(body, cancellationToken);
        if (body.Length > MaxBodyBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        if (
            !Request.Headers.TryGetValue("X-Hub-Signature-256", out var signature)
            || !Verify(body.ToArray(), signature.ToString(), options.Value.WebhookSecret)
        )
            return Unauthorized();
        if (!Guid.TryParse(Request.Headers["X-GitHub-Delivery"], out var deliveryId))
            return BadRequest();
        var eventName = Request.Headers["X-GitHub-Event"].ToString();
        if (
            eventName
            is not (
                "pull_request"
                or "pull_request_review"
                or "issue_comment"
                or "pull_request_review_comment"
                or "check_run"
                or "check_suite"
            )
        )
            return NoContent();
        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(body.ToArray());
        }
        catch (JsonException)
        {
            return BadRequest();
        }
        string repoName;
        long repoId;
        int[] numbers;
        try
        {
            using (json)
            {
                var root = json.RootElement;
                if (!root.TryGetProperty("repository", out var repository))
                    return BadRequest();
                repoName = repository.GetProperty("full_name").GetString()!;
                if (
                    repoName is null
                    || !options.Value.AllowedRepositories.Contains(
                        repoName,
                        StringComparer.OrdinalIgnoreCase
                    )
                )
                    return NoContent();
                repoId = repository.GetProperty("id").GetInt64();
                if (eventName == "issue_comment")
                {
                    if (!root.GetProperty("issue").TryGetProperty("pull_request", out _))
                        return NoContent();
                    numbers = [root.GetProperty("issue").GetProperty("number").GetInt32()];
                }
                else if (eventName is "check_run" or "check_suite")
                {
                    var pullRequests = root.GetProperty(eventName).GetProperty("pull_requests");
                    if (pullRequests.GetArrayLength() == 0)
                        return NoContent();
                    numbers = pullRequests
                        .EnumerateArray()
                        .Select(item => item.GetProperty("number").GetInt32())
                        .Distinct()
                        .ToArray();
                }
                else
                    numbers = [root.GetProperty("pull_request").GetProperty("number").GetInt32()];
                if (numbers.Any(number => number <= 0))
                    return BadRequest();
            }
        }
        catch (KeyNotFoundException)
        {
            return BadRequest();
        }
        catch (InvalidOperationException)
        {
            return BadRequest();
        }
        var added = false;
        foreach (var number in numbers)
        {
            var id = numbers.Length == 1 ? deliveryId : DeriveId(deliveryId, number);
            added |= await store.EnqueueAsync(
                id,
                eventName,
                new PullRequestKey(repoId, repoName, number),
                cancellationToken
            );
        }
        return added ? Accepted() : Ok();
    }

    private static Guid DeriveId(Guid deliveryId, int number)
    {
        Span<byte> input = stackalloc byte[20];
        deliveryId.TryWriteBytes(input);
        BitConverter.TryWriteBytes(input[16..], number);
        return new Guid(SHA256.HashData(input)[..16]);
    }

    private static bool Verify(byte[] body, string signature, string secret)
    {
        if (!signature.StartsWith("sha256=", StringComparison.Ordinal) || signature.Length != 71)
            return false;
        byte[] received;
        try
        {
            received = Convert.FromHexString(signature[7..]);
        }
        catch (FormatException)
        {
            return false;
        }
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        return CryptographicOperations.FixedTimeEquals(expected, received);
    }
}
