using System;
using System.Text;

namespace Nullref.Analyzers.CommandQueryGenerator
{
    internal class CodeWriter
    {
        private StringBuilder Content = new StringBuilder();
        private int IndentLevel { get; set; }
        private ScopeTracker _scopeTracker { get; }

        public CodeWriter()
        {
            _scopeTracker = new ScopeTracker(this);
        }

        public CodeWriter Append(string line)
        {
            Content.Append(line);
            return this;
        }

        public CodeWriter AppendLine(string line)
        {
            Content.Append(new string('\t', IndentLevel)).AppendLine(line);
            return this;
        }

        public CodeWriter AppendLine()
        {
            Content.AppendLine();
            return this;
        }

        public IDisposable BeginScope(string line)
        {
            AppendLine(line);
            return BeginScope();
        }

        public IDisposable BeginScope()
        {
            Content.Append(new string('\t', IndentLevel)).AppendLine("{");
            IndentLevel += 1;
            return _scopeTracker;
        }

        public CodeWriter EndLine()
        {
            Content.AppendLine();
            return this;
        }

        public void EndScope()
        {
            IndentLevel -= 1;
            Content.Append(new string('\t', IndentLevel)).AppendLine("}");
        }

        public CodeWriter StartLine()
        {
            Content.Append(new string('\t', IndentLevel));
            return this;
        }

        public CodeWriter Indent()
        {
            Content.Append("\t");
            return this;
        }

        public override string ToString() => Content.ToString();

        private class ScopeTracker : IDisposable
        {
            public ScopeTracker(CodeWriter parent)
            {
                Parent = parent;
            }
            public CodeWriter Parent { get; }

            public void Dispose()
            {
                Parent.EndScope();
            }
        }
    }
}
