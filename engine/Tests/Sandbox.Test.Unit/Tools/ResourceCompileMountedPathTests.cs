using Editor;
using Sandbox;
using Sandbox.Engine;
using System;
using System.IO;

namespace Tools;

[TestClass]
public class ResourceCompileMountedPathTests
{
	string root;
	string outside;
	AggregateFileSystem mounted;
	LocalFileSystem local;

	[TestInitialize]
	public void Initialize()
	{
		root = Path.Combine( Path.GetTempPath(), $"sbox-mounted-path-{Guid.NewGuid():N}" );
		outside = Path.Combine( Path.GetTempPath(), $"sbox-unmounted-path-{Guid.NewGuid():N}" );
		Directory.CreateDirectory( Path.Combine( root, "sounds" ) );
		Directory.CreateDirectory( outside );

		File.WriteAllText( Path.Combine( root, "sounds", "beep.wav" ), "wav" );
		File.WriteAllText( Path.Combine( root, "sounds", "beep.vsnd_c" ), "compiled" );
		File.WriteAllText( Path.Combine( outside, "external.wav" ), "external" );

		local = new LocalFileSystem( root );
		mounted = new AggregateFileSystem();
		mounted.Mount( local );
	}

	[TestCleanup]
	public void Cleanup()
	{
		mounted?.Dispose();
		local?.Dispose();
		if ( Directory.Exists( root ) ) Directory.Delete( root, true );
		if ( Directory.Exists( outside ) ) Directory.Delete( outside, true );
	}

	[TestMethod]
	[DataRow( "sounds/beep.wav", "sounds/beep.wav" )]
	[DataRow( "/sounds/beep.wav", "sounds/beep.wav" )]
	[DataRow( "/Sounds/Beep.wav", "Sounds/Beep.wav" )]
	[DataRow( "sounds/beep.vsnd_c", null )]
	[DataRow( "/sounds/beep.vsnd_c", null )]
	[DataRow( "/sounds/missing.wav", null )]
	public void VirtualPathsResolveWithOrWithoutLeadingSlash( string input, string expected )
	{
		using var scope = new GlobalContext.GlobalContextScope( new GlobalContext { FileMount = mounted } );

		Assert.AreEqual( expected, ResourceCompileContextImp.MountedPath( input ) );
	}

	[TestMethod]
	public void PhysicalPathsResolveWhenMountedAndExist()
	{
		using var scope = new GlobalContext.GlobalContextScope( new GlobalContext { FileMount = mounted } );

		var source = Path.Combine( root, "sounds", "beep.wav" );
		var compiled = Path.Combine( root, "sounds", "beep.vsnd_c" );
		var missing = Path.Combine( root, "sounds", "missing.wav" );
		var unmounted = Path.Combine( outside, "external.wav" );

		Assert.AreEqual( "sounds/beep.wav", ResourceCompileContextImp.MountedPath( source ) );
		Assert.AreEqual( "sounds/beep.vsnd_c", ResourceCompileContextImp.MountedPath( compiled ) );
		Assert.IsNull( ResourceCompileContextImp.MountedPath( missing ) );
		Assert.IsNull( ResourceCompileContextImp.MountedPath( unmounted ) );
	}
}
