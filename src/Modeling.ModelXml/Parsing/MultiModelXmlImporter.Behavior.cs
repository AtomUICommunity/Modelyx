using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

public sealed partial class MultiModelXmlImporter
{
    /// <summary>从 BPM/OOM 的局部 XML Id 建立对象索引，再将模型关系和图符引用绑定为稳定标识。</summary>
    private static PdmImportResult ImportBehaviorXml(XElement model, string source, ModelKind kind) =>
        new BehaviorModelXmlReader(model, source, kind).Read();
}
