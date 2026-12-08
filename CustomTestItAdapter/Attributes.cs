using System;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace CustomTestItAdapter
{
    [AttributeUsage(AttributeTargets.Method)]
    public class ExternalIdAttribute : NUnitAttribute, IApplyToTest
    {
        private readonly string _id;
        public ExternalIdAttribute(string id) => _id = id;
        public void ApplyToTest(Test test) => test.Properties.Add("ExternalId", _id);
    }

    [AttributeUsage(AttributeTargets.Method)]
    public class WorkItemIdsAttribute : NUnitAttribute, IApplyToTest
    {
        private readonly string[] _ids;
        public WorkItemIdsAttribute(params string[] ids) => _ids = ids;
        public void ApplyToTest(Test test) => test.Properties.Add("WorkItemIds", _ids);
    }
}