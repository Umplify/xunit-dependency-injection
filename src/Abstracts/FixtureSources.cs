using Microsoft.Extensions.FileProviders;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Lets members of a fixture that add to an <see cref="IConfigurationBuilder"/> add to the middle of a configuration
/// that something else has built.
/// </summary>
internal static class FixtureSources
{
	/// <summary>Finds out which sources a member adds.</summary>
	/// <param name="add">The member.</param>
	/// <param name="files">Where it finds its files.</param>
	/// <param name="earlier">
	/// The sources that come before. The member can read their settings, for example to find out where the secrets are.
	/// </param>
	public static List<IConfigurationSource> Collect(Action<IConfigurationBuilder> add, IFileProvider files, IEnumerable<IConfigurationSource> earlier)
	{
		var builder = new ConfigurationBuilder().SetFileProvider(files);
		IConfigurationSource[] existing = [.. earlier];
		foreach (var source in existing)
		{
			builder.Add(source);
		}
		add(builder);
		return [.. builder.Sources.Except(existing).Select(source => WithDefaultsOf(builder, source))];
	}

	/// <summary>Lets a source for a file keep the base path of the builder it was added to.</summary>
	public static IConfigurationSource WithDefaultsOf(IConfigurationBuilder builder, IConfigurationSource source)
	{
		(source as FileConfigurationSource)?.EnsureDefaults(builder);
		return source;
	}
}
