namespace Spondere.Client.Config;


    /// <summary>The outcome of resolving a stream's effective config.</summary>
    /// <remarks>
    /// An expected failure is a typed value, not an exception, and it carries the config issues that ended the
    /// chain so the caller can log what the user has to fix rather than a category.
    /// </remarks>
    internal sealed record StreamConfigValuesResult
    {
        /// <summary>The resolved config values.</summary>
        /// <value>Null when the chain failed.</value>
        public ConfigValues? ConfigValues { get; }

        /// <summary>The ids of the nodes a projection input control fires.</summary>
        /// <value>Empty when no control claims a node, or when the chain failed.</value>
        public IReadOnlySet<string> ControlBoundNodeIds { get; }

        /// <summary>The issues that ended the chain.</summary>
        /// <value>Empty when the config resolved. Never null.</value>
        public IReadOnlyList<ConfigIssue> Issues { get; }

        /// <summary>The reason the chain failed.</summary>
        /// <value>Null when the config resolved.</value>
        public string? Error { get; }

        /// <summary>Whether the chain produced resolved config values.</summary>
        public bool IsResolved => ConfigValues is not null;

        private StreamConfigValuesResult(
            ConfigValues? resolvedConfigValues,
            IReadOnlySet<string> controlBoundNodeIds,
            IReadOnlyList<ConfigIssue> issues,
            string? error)
        {
            ConfigValues = resolvedConfigValues;
            ControlBoundNodeIds = controlBoundNodeIds;
            Issues = issues;
            Error = error;
        }

        /// <summary>Creates the result for a config that resolved.</summary>
        /// <param name="surface">The surface the config was resolved against.</param>
        /// <param name="configValues">The resolved config values.</param>
        /// <returns>A resolved result. Never null.</returns>
        public static StreamConfigValuesResult Resolved(ConfigSurface surface, ConfigValues configValues)
        {
            // The nodes a control fires are the ones the extractor claimed, so both paths
            // read one rule: a trigger node has one binding.
            IReadOnlySet<string> controlBoundNodeIds = surface.Inputs
                .Where(input => input.ControlBinding is not null)
                .Select(input => input.NodeId)
                .ToHashSet();

            return new StreamConfigValuesResult(configValues, controlBoundNodeIds, [], null);
        }

        /// <summary>Creates the result for a chain that reported issues.</summary>
        /// <param name="error">Reason the chain failed.</param>
        /// <param name="issues">The issues that ended it.</param>
        /// <returns>An unresolved result. Never null.</returns>
        public static StreamConfigValuesResult Failed(string error, IReadOnlyList<ConfigIssue> issues) =>
            new(null, new HashSet<string>(), issues, error);
    }
