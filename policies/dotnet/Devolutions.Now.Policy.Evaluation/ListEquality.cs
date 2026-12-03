namespace Devolutions.Now.Policy.Evaluation;

/// <summary>Value equality over the lists that records hold, which the compiler's record equality would compare by reference.</summary>
internal static class ListEquality
{
    internal static bool Equal<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        return left is not null && right is not null && left.SequenceEqual(right);
    }

    internal static int Hash<T>(IReadOnlyList<T>? list)
    {
        HashCode hash = default;
        if (list is null)
        {
            return hash.ToHashCode();
        }

        hash.Add(list.Count);
        foreach (T item in list)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}