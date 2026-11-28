namespace Cozy.Social.Capacity;

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Media;

public static class MediaWorkload
{
  public static async Task<int> RunAsync(CapacityOptions options, CancellationToken ct)
  {
    using var http = Program.Http();
    var tokens = Fixture.Tokens();
    var topology = await OwnedRuntime.LoadAsync(options, ct);
    var fixture = await Fixture.LoadAsync(options, tokens, http, ct);
    var actors = fixture.Participants.GroupBy(p => p.ConversationId).Select(group => group.First()).ToArray();
    if (actors.Length < 2) throw new ArgumentException("Media ACL measurement requires at least two independent accepted rooms.");
    var image = Png(800, 600);
    var uploads = new LatencyRecorder();
    var processing = new LatencyRecorder();
    var downloads = new LatencyRecorder();
    long uploadedBytes = 0, downloadedBytes = 0, completed = 0, errors = 0;
    var unauthorizedDenied = false;
    var anonymousDenied = false;
    var sampler = new ResourceSampler(topology, http);
    var before = await sampler.SampleAsync(ct);
    var journal = Path.Combine(options.OutputDirectory, "media-saved-acknowledgements.bin");
    using var acknowledgements = new AckJournal(journal);
    var started = Stopwatch.GetTimestamp();
    long ordinal = 0;
    while (Stopwatch.GetElapsedTime(started) < options.Duration)
    {
      var actor = actors[(int)(ordinal % actors.Length)];
      var api = options.Apis[(int)(ordinal % options.Apis.Length)];
      try
      {
        var upload = await Fixture.CallAsync<AttachmentUploadDto>(http, tokens, actor.UserId, HttpMethod.Post,
          new(api, $"api/v1/chat/conversations/{actor.ConversationId}/attachments"),
          new CreateMediaUpload("capacity.png", "image/png", image.Length), ct, Guid.NewGuid().ToString("N"));
        if (upload.MaximumBytes < image.Length || !upload.UploadPath.StartsWith(
          $"/api/v1/chat/conversations/{actor.ConversationId:D}/attachments/{upload.Id:D}/content", StringComparison.Ordinal))
          throw new InvalidDataException("Private upload grant did not match its authorized room and attachment.");
        var uploadAt = Stopwatch.GetTimestamp();
        using (var request = Fixture.Request(tokens, actor.UserId, HttpMethod.Put, new(api, upload.UploadPath)))
        {
          request.Content = new ByteArrayContent(image);
          request.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
          using var response = await http.SendAsync(request, ct);
          if (response.StatusCode != HttpStatusCode.NoContent) throw new InvalidDataException("Private content upload failed.");
        }
        uploads.Record(Stopwatch.GetElapsedTime(uploadAt));
        uploadedBytes += image.Length;
        var processAt = Stopwatch.GetTimestamp();
        await Fixture.CallAsync<AttachmentStatusDto>(http, tokens, actor.UserId, HttpMethod.Post,
          new(api, $"api/v1/chat/conversations/{actor.ConversationId}/attachments/{upload.Id}/complete"), null, ct);
        AttachmentStatusDto status;
        do
        {
          if (Stopwatch.GetElapsedTime(processAt) > TimeSpan.FromMinutes(2))
            throw new InvalidDataException("Private image processing timed out.");
          await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
          status = await Fixture.CallAsync<AttachmentStatusDto>(http, tokens, actor.UserId, HttpMethod.Get,
            new(api, $"api/v1/chat/conversations/{actor.ConversationId}/attachments/{upload.Id}/status"), null, ct);
          if (status.State.Equals("failed", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Private image processing failed.");
        } while (!status.State.Equals("ready", StringComparison.OrdinalIgnoreCase));
        processing.Record(Stopwatch.GetElapsedTime(processAt));
        var saved = await Fixture.CallAsync<MessageDto>(http, tokens, actor.UserId, HttpMethod.Post,
          new(api, $"api/v1/chat/conversations/{actor.ConversationId}/messages"),
          new { conversationId = actor.ConversationId, clientMessageId = Guid.NewGuid(), attachmentId = upload.Id, text = (string?)null }, ct);
        if (saved.ConversationId != actor.ConversationId || saved.SenderId != actor.UserId || saved.AttachmentId != upload.Id)
          throw new InvalidDataException("Private image message acknowledgement did not match its ACL grant.");
        acknowledgements.Append(saved);
        var content = new Uri(api, $"api/v1/chat/conversations/{actor.ConversationId}/attachments/{upload.Id}/content?variant=medium");
        foreach (var recipient in fixture.Participants.Where(p => p.ConversationId == actor.ConversationId))
        {
          var downloadAt = Stopwatch.GetTimestamp();
          using var request = Fixture.Request(tokens, recipient.UserId, HttpMethod.Get, content);
          using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
          if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "image/webp" ||
              response.Headers.CacheControl is not { Private: true, NoStore: true })
            throw new InvalidDataException("Authorized private image download was not private WebP content.");
          await using var stream = await response.Content.ReadAsStreamAsync(ct);
          var buffer = new byte[65_536];
          long received = 0;
          int read;
          while ((read = await stream.ReadAsync(buffer, ct)) > 0) received += read;
          if (received == 0) throw new InvalidDataException("Authorized image download returned no bytes.");
          downloadedBytes += received;
          downloads.Record(Stopwatch.GetElapsedTime(downloadAt));
        }
        if (!anonymousDenied || !unauthorizedDenied)
        {
          using var anonymous = await http.GetAsync(content, ct);
          anonymousDenied = anonymous.StatusCode == HttpStatusCode.Unauthorized;
          var outsider = fixture.Participants.First(p => p.ConversationId != actor.ConversationId);
          using var request = Fixture.Request(tokens, outsider.UserId, HttpMethod.Get, content);
          using var denied = await http.SendAsync(request, ct);
          unauthorizedDenied = denied.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound;
          if (!anonymousDenied || !unauthorizedDenied)
            throw new InvalidDataException("Private media was accessible to an ineligible or anonymous reader.");
        }
        completed++;
      }
      catch (Exception error) when (!ct.IsCancellationRequested &&
        error is HttpRequestException or IOException or OperationCanceledException)
      {
        errors++;
      }
      ordinal++;
    }
    acknowledgements.Flush();
    var elapsed = Stopwatch.GetElapsedTime(started);
    var audit = await DurabilityAudit.VerifyAsync(journal, ct);
    var after = await sampler.SampleAsync(ct);
    await Program.SaveAsync(options, "media-result.json", new
    {
      scenario = "media", textCapacityQualified = false, smoke = options.Smoke,
      dimensions = new { width = 800, height = 600 }, requestContentType = "image/png",
      uploadProtocol = "authenticated raw PUT per actual ChatImagesController contract",
      elapsedSeconds = elapsed.TotalSeconds, completedImages = completed, unexpectedErrors = errors,
      uploadedBytes, downloadedBytes, uploadedBytesPerSecond = uploadedBytes / elapsed.TotalSeconds,
      authorizedDownloadedBytesPerSecond = downloadedBytes / elapsed.TotalSeconds,
      upload = uploads.Snapshot(), processing = processing.Snapshot(), authorizedDownload = downloads.Snapshot(),
      anonymousDenied, unauthorizedDenied, durableAcknowledgements = audit, resourcesBefore = before, resourcesAfter = after,
      allEligibleMembersOfCompletedImageRoomsDownloaded = completed > 0 && errors == 0,
      failedAndTimedOutImagesCounted = errors
    }, ct);
    Console.WriteLine($"Separate media measurement: images={completed}; errors={errors}; uploaded={uploadedBytes}; authorized-download-bytes={downloadedBytes}; text-capacity-qualified=false.");
    return completed > 0 && errors == 0 && audit.Complete && anonymousDenied && unauthorizedDenied ? 0 : 1;
  }

  public static byte[] Png(int width, int height)
  {
    if (width is < 1 or > 2048 || height is < 1 or > 2048)
      throw new ArgumentOutOfRangeException(nameof(width));
    using var png = new MemoryStream();
    png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
    var header = new byte[13];
    BinaryPrimitives.WriteInt32BigEndian(header, width);
    BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
    header[8] = 8; header[9] = 2;
    Chunk(png, "IHDR", header);
    using var pixels = new MemoryStream();
    using (var compress = new ZLibStream(pixels, CompressionLevel.Fastest, leaveOpen: true))
    {
      var row = new byte[width * 3 + 1];
      for (var index = 0; index < height; index++)
      {
        RandomNumberGenerator.Fill(row.AsSpan(1));
        compress.Write(row);
      }
    }
    Chunk(png, "IDAT", pixels.ToArray());
    Chunk(png, "IEND", []);
    return png.ToArray();
  }

  private static void Chunk(Stream output, string kind, byte[] data)
  {
    Span<byte> integer = stackalloc byte[4];
    BinaryPrimitives.WriteInt32BigEndian(integer, data.Length);
    output.Write(integer);
    var type = Encoding.ASCII.GetBytes(kind);
    output.Write(type);
    output.Write(data);
    uint crc = uint.MaxValue;
    foreach (var value in type.Concat(data))
    {
      crc ^= value;
      for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320);
    }
    BinaryPrimitives.WriteUInt32BigEndian(integer, ~crc);
    output.Write(integer);
  }
}
