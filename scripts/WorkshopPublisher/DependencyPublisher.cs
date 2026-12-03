namespace RackTide.Workshop;

internal readonly record struct DependencyReceipt(int Result,ulong Parent,ulong Child);
internal enum DependencyState { AlreadyPresent, Added }

internal static class DependencyPublisher
{
    public static DependencyState Ensure(ulong parent,ulong child,Func<ulong,ulong,bool> contains,
        Func<ulong,ulong,DependencyReceipt> add)
    {
        if(parent is 0 or ulong.MaxValue||child is 0 or ulong.MaxValue||parent==child)
            throw new ArgumentException("Choose distinct, existing Workshop item IDs for the dependency.");
        if(contains(parent,child))return DependencyState.AlreadyPresent;

        // Another publisher may add this pair after our initial read. Only an
        // OK or DuplicateRequest receipt for this exact pair can be verified.
        var result=add(parent,child);
        if(result.Result is not (1 or 29))
            throw new InvalidOperationException($"AddDependency failed with Steam EResult {result.Result}. Content may already be uploaded; do not recreate or automatically re-upload the item.");
        if(result.Parent!=parent||result.Child!=child)
            throw new InvalidOperationException("Steam returned a dependency receipt for a different item pair.");
        if(!contains(parent,child))
            throw new InvalidOperationException("Steam did not confirm the requested dependency in a fresh query. Content may already be uploaded; inspect the existing item before retrying.");
        return result.Result==1?DependencyState.Added:DependencyState.AlreadyPresent;
    }
}
