using Sandbox;
using Sandbox.SolutionGenerator;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;

namespace Tools;

/// <summary>
/// Generated launch settings point IDEs at the editor executable.
/// </summary>
[TestClass]
public class SolutionGeneratorTests
{
	/// <summary>
	/// IDEs resolve a relative executablePath from workingDirectory, which is the project folder.
	/// </summary>
	[TestMethod]
	public void LaunchSettingsExePathIsRelativeToProject()
	{
		var root = Path.Combine( Path.GetTempPath(), $"slngen_{Guid.NewGuid():N}" );
		var game = Path.Combine( root, "game" );
		var code = Path.Combine( root, "project", "Code" );
		Directory.CreateDirectory( game );
		Directory.CreateDirectory( code );

		try
		{
			var generator = new Generator();
			generator.AddProject( "game", "local.test", "Test", code, new Compiler.Configuration() );
			generator.Run( "sbox.exe", "bin/managed", "test.slnx", game, Path.Combine( root, "project" ) );

			using var json = JsonDocument.Parse( File.ReadAllText( Path.Combine( code, "Properties", "launchSettings.json" ) ) );
			var profile = json.RootElement.GetProperty( "profiles" ).GetProperty( "Editor" );
			var exe = Path.GetFullPath( Path.Combine( code, profile.GetProperty( "executablePath" ).GetString() ) );

			Assert.AreEqual( Path.Combine( game, OperatingSystem.IsWindows() ? "sbox-dev.exe" : "sbox-dev" ), exe );
			Assert.AreEqual( "$(MSBuildProjectDirectory)", profile.GetProperty( "workingDirectory" ).GetString() );
		}
		finally
		{
			Directory.Delete( root, true );
		}
	}

	[TestMethod]
	[DataRow( "/tmp/S&box Projects/addon/.sbox/bin/package.facepunch.sandbox.dll" )]
	[DataRow( @"C:\Projects\addon\.sbox\bin\package.facepunch.sandbox.dll" )]
	[DataRow( "package.facepunch.sandbox.dll" )]
	public void AssemblyPackageReferencesEmitReferenceElements( string assemblyReference )
	{
		WithAddonCsproj( p =>
		{
			p.PackageReferences.Add( assemblyReference );
		}, ( addon, csprojPath ) =>
		{
			var doc = XDocument.Parse( File.ReadAllText( csprojPath ) );
			var references = doc.Descendants( "Reference" )
				.Select( x => (string)x.Attribute( "Include" ) )
				.ToList();

			CollectionAssert.Contains( references, assemblyReference );
			Assert.AreEqual( 0, doc.Descendants( "ProjectReference" ).Count() );
			Assert.IsFalse( doc.DescendantNodes().OfType<XComment>().Any(), $"Unexpected comment in {addon.Name}.csproj" );
			AssertNoStrayItemGroupText( doc );
		} );
	}

	[TestMethod]
	public void ProjectAndUnresolvedPackageReferencesEmitValidXml()
	{
		WithAddonCsproj( p =>
		{
			p.PackageReferences.Add( "local.referenced" );
			p.PackageReferences.Add( "missing.package" );
		}, ( _, csprojPath ) =>
		{
			var doc = XDocument.Parse( File.ReadAllText( csprojPath ) );

			var projectRefs = doc.Descendants( "ProjectReference" )
				.Select( x => (string)x.Attribute( "Include" ) )
				.ToList();
			Assert.AreEqual( 1, projectRefs.Count );
			StringAssert.EndsWith( projectRefs[0], "referenced.csproj" );

			var comments = doc.DescendantNodes().OfType<XComment>().Select( x => x.Value ).ToList();
			Assert.AreEqual( 1, comments.Count );
			StringAssert.Contains( comments[0], "Couldn't find project 'missing.package' for test_addon to reference" );

			AssertNoStrayItemGroupText( doc );
		}, includeReferencedProject: true );
	}

	static void WithAddonCsproj( Action<ProjectInfo> configureAddon, Action<ProjectInfo, string> assert, bool includeReferencedProject = false )
	{
		var root = Path.Combine( Path.GetTempPath(), $"sbox-slngen-{Guid.NewGuid():N}" );
		var gameRoot = Path.Combine( root, "game" );
		var managedRoot = Path.Combine( gameRoot, "bin", "managed" );
		var addonRoot = Path.Combine( root, "addon" );
		var addonCode = Path.Combine( addonRoot, "Code" );

		Directory.CreateDirectory( managedRoot );
		Directory.CreateDirectory( addonCode );

		try
		{
			var generator = new Generator();

			if ( includeReferencedProject )
			{
				var referencedCode = Path.Combine( root, "referenced", "Code" );
				Directory.CreateDirectory( referencedCode );
				var referenced = generator.AddProject( "game", "local.referenced", "referenced", referencedCode, new Compiler.Configuration() );
				referenced.SandboxProjectFilePath = Path.Combine( root, "referenced", ".sbproj" );
			}

			var addon = generator.AddProject( "addon", "local.test_addon", "test_addon", addonCode, new Compiler.Configuration() );
			addon.SandboxProjectFilePath = Path.Combine( addonRoot, ".sbproj" );
			configureAddon( addon );

			generator.Run( "sbox-dev", "bin/managed", "test_addon.slnx", gameRoot, addonRoot );

			assert( addon, addon.CsprojPath );
		}
		finally
		{
			if ( Directory.Exists( root ) )
				Directory.Delete( root, true );
		}
	}

	static void AssertNoStrayItemGroupText( XDocument doc )
	{
		var strayText = doc.Descendants( "ItemGroup" )
			.SelectMany( g => g.Nodes().OfType<XText>() )
			.Where( t => !string.IsNullOrWhiteSpace( t.Value ) )
			.Select( t => t.Value.Trim() )
			.ToList();

		Assert.AreEqual( 0, strayText.Count, $"Unexpected text inside <ItemGroup>: {string.Join( ", ", strayText )}" );
	}
}
