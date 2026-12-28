using System;
using System.Linq.Expressions;
using Dapper;

namespace NzbDrone.Core.Datastore
{
    public abstract class WhereBuilder : ExpressionVisitor
    {
        public DynamicParameters Parameters { get; protected set; }

        // Since C# 14 "array.Contains(x)" binds to MemoryExtensions.Contains and the array is converted
        // to a span first. This gives back the array (or list) behind that conversion.
        protected static bool TryUnwrapSpanImplicitCast(Expression expression, out Expression result)
        {
            if (expression is MethodCallExpression { Method: { Name: "op_Implicit", DeclaringType: { IsGenericType: true } implicitCastDeclaringType }, Arguments: { Count: 1 } arguments }
                && implicitCastDeclaringType.GetGenericTypeDefinition() is var genericTypeDefinition
                && (genericTypeDefinition == typeof(Span<>) || genericTypeDefinition == typeof(ReadOnlySpan<>)))
            {
                result = arguments[0];
                return true;
            }

            result = null;
            return false;
        }
    }
}
