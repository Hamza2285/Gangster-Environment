// Prototype Collection - Street Props
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

namespace AmplifyCreations.PrototypeCollection.StreetProps
{
	public class Preferences
	{		
		private static readonly GUIContent StartUp = new GUIContent( "Show start screen on Unity launch" );
		public static readonly string PrefHashGUIDBase64 = "Kz/ZJqsj7kSIf9yCXV4UdA==";
		// Fixed key (was + Application.productName, which Unity forbids while the start screen window is being
		// constructed: the error froze Play mode on frame 1 with Error Pause on).
		public static readonly string PrefStartUp = PrefHashGUIDBase64 + "Gangster-Environment";
		public static bool GlobalStartUp = true;
	}
}