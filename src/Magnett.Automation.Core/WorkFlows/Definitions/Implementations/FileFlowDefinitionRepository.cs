using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Magnett.Automation.Core.Commons;
using Magnett.Automation.Core.WorkFlows.Definitions.Exceptions;
using Magnett.Automation.Core.WorkFlows.Definitions.Loaders;
using Magnett.Automation.Core.WorkFlows.Definitions.Loaders.Implementations;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization;
using Magnett.Automation.Core.WorkFlows.Definitions.Serialization.Models;
using Magnett.Automation.Core.WorkFlows.Definitions.Validation;
using Magnett.Automation.Core.WorkFlows.Definitions.Validation.Implementations;

namespace Magnett.Automation.Core.WorkFlows.Definitions.Implementations;

/// <summary>
/// An <see cref="IFlowDefinitionRepository"/> that keeps one JSON file per version at
/// <c>&lt;directory&gt;/&lt;lower-case key&gt;/&lt;version&gt;.json</c>. The JSON is the
/// <see cref="FlowDefinitionModel"/> that <see cref="JsonFlowDefinitionLoader"/> reads and writes.
/// </summary>
/// <remarks>
/// Only Core definitions can be stored. Reads take no lock. Files that are not a version file
/// (<c>.&lt;guid&gt;.tmp</c>, <c>.&lt;version&gt;.lock</c>, <c>01.json</c>, ...) are ignored. When the
/// highest version file is corrupt, <see cref="GetAsync"/> fails and does not fall back to a lower version.
/// </remarks>
public sealed class FileFlowDefinitionRepository : IFlowDefinitionRepository
{
    private static readonly SemaphoreSlim[] Stripes = Enumerable
        .Range(0, 32)
        .Select(_ => new SemaphoreSlim(1, 1))
        .ToArray();

    private readonly string                  _directory;
    private readonly IFlowDefinitionValidator _validator;
    private readonly IFlowDefinitionLoader    _loader = new JsonFlowDefinitionLoader();

    /// <summary>
    /// Initializes a repository over a folder. The folder does not need to exist, and the constructor
    /// does not touch the file system.
    /// </summary>
    /// <param name="directory">The root folder. It is resolved to a full path once.</param>
    /// <param name="validator">Validates a definition on add and a file on get; defaults to <see cref="FlowDefinitionValidator"/>.</param>
    /// <exception cref="ArgumentNullException">The directory is null.</exception>
    /// <exception cref="ArgumentException">The directory is empty or white space.</exception>
    public FileFlowDefinitionRepository(string directory, IFlowDefinitionValidator? validator = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        _directory = Path.GetFullPath(directory);
        _validator = validator ?? new FlowDefinitionValidator();
    }

    /// <inheritdoc/>
    public async Task<Result<IFlowDefinition>> GetAsync(
        string            key,
        int?              version = null,
        CancellationToken ct      = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        ct.ThrowIfCancellationRequested();

        var invalid = FlowDefinitionKeyRule.Validate(key, version);
        if (invalid != null)
        {
            return Result<IFlowDefinition>.Failure(invalid.Message, invalid);
        }

        var keyFolder = KeyFolder(key);
        var wanted    = version;

        try
        {
            wanted ??= FindLatestVersion(keyFolder);
            if (wanted == null)
            {
                return NotFound(key, version);
            }

            await using var stream = new FileStream(
                VersionPath(keyFolder, wanted.Value),
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                useAsync: true);

            return await ReadAsync(stream, key, wanted.Value, ct);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return NotFound(key, version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var subject = wanted == null
                ? $"Flow definition '{key}'"
                : $"Flow definition '{key}' version {wanted.Value.ToString(CultureInfo.InvariantCulture)}";

            return Result<IFlowDefinition>.Failure($"{subject} could not be read: {ex.Message}", ex);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only Core definitions are accepted: another <see cref="IFlowDefinition"/> fails with
    /// <see cref="NotSupportedException"/>. A definition that fails the validator fails with
    /// <see cref="InvalidFlowDefinitionSchemaException"/>. A lock file <c>.&lt;version&gt;.lock</c> makes
    /// the add exclusive across threads and processes sharing a local folder; a lock left by a crash
    /// blocks only that version and is never removed by the repository.
    /// </remarks>
    public async Task<Result> AddAsync(
        IFlowDefinition   definition,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ct.ThrowIfCancellationRequested();

        var key     = definition.Key.Name;
        var version = definition.Version;

        var invalid = FlowDefinitionKeyRule.Validate(key, version);
        if (invalid != null)
        {
            return Result.Failure(invalid.Message, invalid);
        }

        if (definition is not FlowDefinition coreDefinition)
        {
            var notSupported = new NotSupportedException(
                $"Flow definition '{key}' version {version} cannot be stored: only Core definitions can be stored by the file repository.");
            return Result.Failure(notSupported.Message, notSupported);
        }

        var model  = FlowDefinitionModelMapper.ToModel(coreDefinition);
        var failed = RejectCollidingKeys(model, key, version) ?? Validate(model, key, version);
        if (failed != null)
        {
            return failed;
        }

        var keyFolder = KeyFolder(key);
        var tempPath  = Path.Combine(keyFolder, $".{Guid.NewGuid():N}.tmp");

        try
        {
            Directory.CreateDirectory(keyFolder);

            var written = await WriteTempAsync(model, tempPath, key, version, ct);
            if (written.IsFailure)
            {
                return written;
            }

            return await PublishAsync(tempPath, keyFolder, key, version, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return IoFailure(key, version, ex);
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    // A scoped key is written as scope.name, so distinct nodes or links can end up with the same stored key.
    private static Result? RejectCollidingKeys(FlowDefinitionModel model, string key, int version)
    {
        var duplicate = model.Nodes
                            .GroupBy(n => n.Key, StringComparer.Ordinal)
                            .FirstOrDefault(g => g.Count() > 1)?.Key is { } node
            ? $"node key '{node}'"
            : model.Links
                .GroupBy(l => $"{l.FromNodeKey}.{l.Code}", StringComparer.Ordinal)
                .FirstOrDefault(g => g.Count() > 1)?.Key is { } link
                ? $"link key '{link}'"
                : null;
        if (duplicate == null)
        {
            return null;
        }

        var message = $"Flow definition '{key}' version {version} is not valid: {duplicate} is used more than once once scopes are written as prefixes.";
        return Result.Failure(message, new InvalidFlowDefinitionSchemaException(message));
    }

    private Result? Validate(FlowDefinitionModel model, string key, int version)
    {
        Result validated;
        try
        {
            validated = _validator.Validate(model);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            validated = Result.Failure(ex.Message, ex);
        }

        if (validated.IsSuccess)
        {
            return null;
        }

        var message = $"Flow definition '{key}' version {version} is not valid: {validated.ErrorMessage}";
        var exception = validated.Exception == null
            ? new InvalidFlowDefinitionSchemaException(message)
            : new InvalidFlowDefinitionSchemaException(message, validated.Exception);

        return Result.Failure(message, exception);
    }

    private async Task<Result> WriteTempAsync(FlowDefinitionModel model, string tempPath, string key, int version, CancellationToken ct)
    {
        await using var stream = new FileStream(
            tempPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            4096,
            useAsync: true);

        var saved = await _loader.SaveDocumentAsync(model, stream, ct);
        ct.ThrowIfCancellationRequested();

        if (saved.IsFailure)
        {
            var message = $"Flow definition '{key}' version {version} could not be written: {saved.ErrorMessage}";
            var exception = saved.Exception == null
                ? new IOException(message)
                : new IOException(message, saved.Exception);

            return Result.Failure(message, exception);
        }

        await stream.FlushAsync(ct);
        stream.Flush(flushToDisk: true);

        return Result.Success();
    }

    private static async Task<Result> PublishAsync(string tempPath, string keyFolder, string key, int version, CancellationToken ct)
    {
        var finalPath = VersionPath(keyFolder, version);
        var stripe    = Stripes[(StringComparer.OrdinalIgnoreCase.GetHashCode(finalPath) & int.MaxValue) % Stripes.Length];

        await stripe.WaitAsync(ct);
        try
        {
            var lockPath = Path.Combine(keyFolder, $".{version.ToString(CultureInfo.InvariantCulture)}.lock");

            FileStream lockStream;
            try
            {
                lockStream = new FileStream(
                    lockPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    1,
                    FileOptions.DeleteOnClose);
            }
            catch (IOException ex) when (File.Exists(lockPath))
            {
                var message = $"Flow definition '{key}' version {version} cannot be added: the lock file '{lockPath}' exists. " +
                              "Another process is adding that version, or a crash left the lock.";
                return Result.Failure(message, new IOException(message, ex));
            }

            using (lockStream)
            {
                if (File.Exists(finalPath))
                {
                    return AlreadyExists(key, version);
                }

                try
                {
                    File.Move(tempPath, finalPath, overwrite: false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return File.Exists(finalPath)
                        ? AlreadyExists(key, version)
                        : IoFailure(key, version, ex);
                }

                return Result.Success();
            }
        }
        finally
        {
            stripe.Release();
        }
    }

    private static Result AlreadyExists(string key, int version)
    {
        var exception = new DefinitionAlreadyExistsException(key, version);
        return Result.Failure(exception.Message, exception);
    }

    private static Result IoFailure(string key, int version, Exception ex)
    {
        return Result.Failure($"Flow definition '{key}' version {version} could not be added: {ex.Message}", ex);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
            // Best effort: a failed cleanup must never replace the original failure.
        }
    }

    private async Task<Result<IFlowDefinition>> ReadAsync(Stream stream, string key, int version, CancellationToken ct)
    {
        var loaded = await _loader.LoadDocumentAsync(stream, ct);
        ct.ThrowIfCancellationRequested();

        if (loaded.IsFailure)
        {
            return Corrupt(key, version, loaded.ErrorMessage, loaded.Exception);
        }

        try
        {
            var model     = loaded.Value;
            var validated = _validator.Validate(model);
            if (validated.IsFailure)
            {
                return Corrupt(key, version, validated.ErrorMessage, validated.Exception);
            }

            if (!string.Equals(model.Key, key, StringComparison.OrdinalIgnoreCase) || model.Version != version)
            {
                return Corrupt(
                    key,
                    version,
                    $"the file holds key '{model.Key}' version {model.Version}, which does not match its path",
                    null);
            }

            return Result<IFlowDefinition>.Success(FlowDefinitionModelMapper.ToFlowDefinition(model));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Corrupt(key, version, ex.Message, ex);
        }
    }

    private static Result<IFlowDefinition> Corrupt(string key, int version, string? reason, Exception? inner)
    {
        var message = $"Flow definition '{key}' version {version} is corrupt: {reason}";
        var exception = inner == null
            ? new InvalidFlowDefinitionSchemaException(message)
            : new InvalidFlowDefinitionSchemaException(message, inner);

        return Result<IFlowDefinition>.Failure(message, exception);
    }

    private static Result<IFlowDefinition> NotFound(string key, int? version)
    {
        var exception = new DefinitionNotFoundException(key, version);
        return Result<IFlowDefinition>.Failure(exception.Message, exception);
    }

    private static int? FindLatestVersion(string keyFolder)
    {
        var latest = Directory.EnumerateFiles(keyFolder, "*.json")
            .Select(path => ParseVersion(Path.GetFileNameWithoutExtension(path)))
            .Where(v => v != null)
            .Max();

        return latest;
    }

    private static int? ParseVersion(string stem)
    {
        var isNumber = int.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out var value);

        return isNumber && value > 0 && stem == value.ToString(CultureInfo.InvariantCulture)
            ? value
            : null;
    }

    private string KeyFolder(string key)
    {
        return Path.Combine(_directory, key.ToLowerInvariant());
    }

    private static string VersionPath(string keyFolder, int version)
    {
        return Path.Combine(keyFolder, $"{version.ToString(CultureInfo.InvariantCulture)}.json");
    }
}
