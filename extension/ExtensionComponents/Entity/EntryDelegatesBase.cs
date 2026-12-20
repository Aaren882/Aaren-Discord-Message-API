using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using ArmaExtension.NET.RV;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ExtensionComponents.Entity;

public abstract class EntryDelegatesBase
{
	protected static ILogger<EntryDelegatesBase> Logger { get; private set; } = NullLogger<EntryDelegatesBase>.Instance;
	protected readonly IServiceProvider ServiceProvider;
	protected EntryDelegatesBase(
		ILogger<EntryDelegatesBase> logger,
		IServiceProvider serviceProvider
	)
	{
		Logger = logger;
		ServiceProvider = serviceProvider;
	}

	public delegate RVResult RegistryAction(IServiceProvider sp, in RVMethod method, string[] args);
	private delegate RVResult InnerRegistryAction<in T>(T instance, in RVMethod method, string[] args) where T : EntryDelegatesBase;

	private readonly Dictionary<byte[], RegistryAction> _actionsDict = new(Utf8ByteArrayComparer.Ordinal);
	protected Dictionary<byte[], RegistryAction>.AlternateLookup<ReadOnlySpan<byte>> Actions;

	public virtual RVResult Execute(in RVMethod method)
	{
		var input = method.GetFunctionBuffer();

		//- Trying find the action
		if (!Actions.TryGetValue(input, out var action))
		{
			var functionString = method.GetFunctionString();
			throw new NullReferenceException($"Function \"{functionString}\" is not exist.");
		}

		var argsStringArray = method.GetArgStringArray();
		Logger.LogDebug("Function Found! Passing arguments ([{args}], {ArgsCount})", argsStringArray, argsStringArray.Length);
		return action(ServiceProvider, in method, argsStringArray);
	}

	public unsafe void GetActionsMap<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.NonPublicMethods)] T>() where T : EntryDelegatesBase
	{
		var actionType = typeof(T);
		var instanceMethods = actionType.GetMethods(
				BindingFlags.NonPublic |
				BindingFlags.Instance |
		  		BindingFlags.DeclaredOnly
			);

	//- Filtering signatures
	var methods = instanceMethods
		.Where(m =>
		{
			var p = m.GetParameters();
			if (p.Length != 2) return false;

			var paramCheck = p[0].ParameterType == typeof(RVMethod).MakeByRefType();
			var returnCheck = m.ReturnType == typeof(RVResult);

			return p.Length == 2 && paramCheck && returnCheck;
		}).ToArray();

		foreach (var method in methods)
		{
			Logger.LogDebug("{ActionsMapName} : {MethodName}", nameof(GetActionsMap), method.Name);

			var name = Encoding.UTF8.GetBytes(method.Name);
			var innerDelegate = method.CreateDelegate<InnerRegistryAction<T>>();
			_actionsDict[name] = (sp, in rvMethod, args) =>
			{
				//- Get DI <T> service
				var instance = sp.GetRequiredService<EntryDelegatesBase>();
				return innerDelegate((T)instance, in rvMethod, args);
			};
		}
		Logger.LogInformation("({FuncName}) => {ActionTypeName} registered {Count} key(s).", nameof(GetActionsMap), actionType.FullName, methods.Length);

		//- Update AlterLookup
		Actions = _actionsDict.GetAlternateLookup<ReadOnlySpan<byte>>();
	}

	public sealed class Utf8ByteArrayComparer : IEqualityComparer<byte[]>, IAlternateEqualityComparer<ReadOnlySpan<byte>, byte[]>
	{
		public static Utf8ByteArrayComparer Ordinal { get; } = new();

		// Compare by the signature instead reference
		public bool Equals(byte[]? x, byte[]? y)
		{
			if (ReferenceEquals(x, y)) return true;
			if (x == null || y == null) return false;
			return x.AsSpan().SequenceEqual(y);
		}

		public int GetHashCode(byte[] obj) => GetHashCode(obj.AsSpan());

		// Compare ReadOnlySpan<byte> with byte[] keys in Dictionary
		public bool Equals(ReadOnlySpan<byte> alternate, byte[] other)
		{
			return alternate.SequenceEqual(other);
		}

		// Hashing keys into standalone ones
		public int GetHashCode(ReadOnlySpan<byte> alternate)
		{
			HashCode hash = new();
			hash.AddBytes(alternate);
			return hash.ToHashCode();
		}

		// When GetAlternateLookup() it'll write Span as hashed byte[] and save into "AlternateLookup"
		public byte[] Create(ReadOnlySpan<byte> alternate) => alternate.ToArray();
	}
}
