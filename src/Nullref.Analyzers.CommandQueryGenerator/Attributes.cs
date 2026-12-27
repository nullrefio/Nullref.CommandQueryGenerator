using System;

namespace Nullref.Analyzers.CommandQueryGenerator
{
    public abstract class BaseMethodAttribute : System.Attribute
    {
        public string Alias { get; protected set; } = null;
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class CommandMethodAttribute : BaseMethodAttribute
    {
        public CommandMethodAttribute(string alias = null, bool doPublish = true, System.Type modelType = null)
        {
            Alias = alias;
            ModelType = modelType;
            DoPublish = doPublish;
        }

        public bool DoPublish { get; } = true;
        public System.Type ModelType { get; }
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class QueryMethodAttribute : BaseMethodAttribute
    {
        public QueryMethodAttribute(string alias = null)
        {
            Alias = alias;
        }
    }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
    public sealed class CommandQueryRootnamespaceAttribute : System.Attribute
    {
        public CommandQueryRootnamespaceAttribute(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentNullException(nameof(name));
            Name = name;
        }

        public string Name { get; } = null;
    }

}
