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

        try
        {
            var wanted = version ?? FindLatestVersion(keyFolder);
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
            return Result<IFlowDefinition>.Failure(
                $"Flow definition '{key}' could not be read: {ex.Message}", ex);
        }
    }

    /// <inheritdoc/>
    public Task<Result> AddAsync(
        IFlowDefinition   definition,
        CancellationToken ct = default)
    {
        throw new NotImplementedException();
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
