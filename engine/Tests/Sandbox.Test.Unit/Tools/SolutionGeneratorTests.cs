using Sandbox;
using Sandbox.SolutionGenerator;
using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Tools;

[TestClass]
public class SolutionGeneratorTests
{
	string directory;

	[TestInitialize]
	public void Initialize()
	{
		directory = Path.Combine( Path.GetTempPath(), $"sbox-slngen-{Guid.NewGuid():N}" );
		Directory.CreateDirectory( directory );
	}

	[TestCleanup]
	public void Cleanup()
	{
		if ( Directory.Exists( directory ) )
			Directory.Delete( directory, true );
	}

	[TestMethod]
	[DataRow( "/tmp/S&box Projects/addon/.sbox/bin/package.facepunch.sandbox.dll" )]
	[DataRow( @"C:\Projects\addon\.sbox\bin\package.facepunch.sandbox.dll" )]
	[DataRow( "package.facepunch.sandbox.dll" )]
	public void AssemblyPackageReferencesEmitReferenceElements( string assemblyReference )
	{
		var addon = GenerateAddonCsproj( out var csprojPath, p =>
		{
			p.PackageReferences.Add( assemblyReference );
		} );

		var doc = XDocument.Parse( File.ReadAllText( csprojPath ) );
		var references = doc.Descendants( "Reference" )
			.Select( x => (string)x.Attribute( "Include" ) )
			.ToList();

		CollectionAssert.Contains( references, assemblyReference );
		Assert.AreEqual( 0, doc.Descendants( "ProjectReference" ).Count() );
		Assert.IsFalse( doc.DescendantNodes().OfType<XComment>().Any(), $"Unexpected comment in {addon.Name}.csproj" );
		AssertNoStrayItemGroupText( doc );
	}

	[TestMethod]
	public void ProjectAndUnresolvedPackageReferencesEmitValidXml()
	{
		GenerateAddonCsproj( out var csprojPath, p =>
		{
			p.PackageReferences.Add( "local.mylib" );
			p.PackageReferences.Add( "missing.package" );
		}, includeLibrary: true );

		var doc = XDocument.Parse( File.ReadAllText( csprojPath ) );

		var projectRefs = doc.Descendants( "ProjectReference" )
			.Select( x => (string)x.Attribute( "Include" ) )
			.ToList();
		Assert.AreEqual( 1, projectRefs.Count );
		StringAssert.EndsWith( projectRefs[0], "mylib.csproj" );

		var comments = doc.DescendantNodes().OfType<XComment>().Select( x => x.Value ).ToList();
		Assert.AreEqual( 1, comments.Count );
		StringAssert.Contains( comments[0], "Couldn't find project 'missing.package' for test_addon to reference" );

		AssertNoStrayItemGroupText( doc );
	}

	ProjectInfo GenerateAddonCsproj( out string csprojPath, Action<ProjectInfo> configureAddon, bool includeLibrary = false )
	{
		var gameRoot = Path.Combine( directory, "game" );
		var managedRoot = Path.Combine( gameRoot, "bin", "managed" );
		var addonRoot = Path.Combine( directory, "addon" );
		var addonCode = Path.Combine( addonRoot, "Code" );

		Directory.CreateDirectory( managedRoot );
		Directory.CreateDirectory( addonCode );

		var generator = new Generator();

		if ( includeLibrary )
		{
			var libCode = Path.Combine( directory, "mylib", "Code" );
			Directory.CreateDirectory( libCode );
			var lib = generator.AddProject( "library", "local.mylib", "mylib", libCode, new Compiler.Configuration() );
			lib.SandboxProjectFilePath = Path.Combine( directory, "mylib", ".sbproj" );
		}

		var addon = generator.AddProject( "addon", "local.test_addon", "test_addon", addonCode, new Compiler.Configuration() );
		addon.SandboxProjectFilePath = Path.Combine( addonRoot, ".sbproj" );
		configureAddon( addon );

		generator.Run( "sbox-dev", "bin/managed", "test_addon.slnx", gameRoot, addonRoot );

		csprojPath = addon.CsprojPath;
		return addon;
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
