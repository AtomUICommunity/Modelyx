using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Validation;
using Modeling.Database.Dialects;
using Modeling.Domain.Configuration;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;
using Modeling.ModelXml.Parsing;

namespace Modeling.ModelXml.Export;

/// <summary>
/// 标准 `.pdm` XML 反向导出器，写出完整的 <c>xmlns:a="attribute"</c>、<c>xmlns:c="collection"</c>、
/// <c>xmlns:o="object"</c> 结构，导出工作台已实现的物理对象与图纸属性。
/// </summary>
public sealed class PdmXmlExporter : IPdmXmlExporter
{
    private readonly DdlGeneratorRegistry _types = new(new ModelValidator());
    private const double PdmCoordinateScale = DiagramPageSetup.DiagramUnitsPerPdmCoordinate;

    /// <summary>
    /// 初始化 PDM XML 反向导出器实例。
    /// </summary>
    public PdmXmlExporter()
    {
    }

    /// <summary>
    /// 将内部模型文档导出为标准 `.pdm` XML 文本。
    /// </summary>
    /// <param name="document">待导出的模型文档。</param>
    /// <returns>UTF-8 格式化的 `.pdm` XML 文本。</returns>
    public string ExportToPdmXml(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var profile = document.DbmsProfiles.FirstOrDefault(p => p.Dialect == document.TargetDialect);
        XNamespace a = PdmXmlNamespaces.AttributeNs;
        XNamespace c = PdmXmlNamespaces.CollectionNs;
        XNamespace o = PdmXmlNamespaces.ObjectNs;

        int nextXmlId = 1;
        // 源文件为所有对象按同一序列分配 o1、o2 等引用标识。
        string NextId() => $"o{nextXmlId++}";
        string rootId = NextId();

        Dictionary<string, string> domainXmlIds = new(StringComparer.Ordinal);
        Dictionary<string, string> tableXmlIds = new(StringComparer.Ordinal);
        Dictionary<string, string> columnXmlIds = new(StringComparer.Ordinal);
        Dictionary<string, string> indexXmlIds = new(StringComparer.Ordinal);
        Dictionary<string, string> keyXmlIds = new(StringComparer.Ordinal);
        Dictionary<string, string> fkXmlIds = new(StringComparer.Ordinal);
        Dictionary<string, XElement> packageElements = new(StringComparer.Ordinal);
        string modelId = FormatObjectId(document.Id);

        XElement modelElement = new(
            o + "Model",
            new XAttribute("Id", NextId()),
            new XElement(a + "ObjectID", modelId),
            new XElement(a + "Name", document.DisplayName),
            new XElement(a + "Code", SanitizeCode(document.DisplayName)));

        // 1. 导出 DBMS 目标方言声明
        PdmDbmsDefinition? dbms = PdmDbmsDefinition.Find(document.TargetDialect, document.TargetDialectVersion);
        string dbmsName = dbms?.Name ?? FormatDbmsDisplayName(document.TargetDialect, document.TargetDialectVersion);
        string dbmsCode = dbms?.Code ?? FormatDbmsCode(document.TargetDialect, document.TargetDialectVersion);
        string dbmsId = NextId();
        const string dbmsClassId = "4BA9F647-DAB1-11D1-9944-006097355D9B";
        XElement shortcut = new(o + "Shortcut", new XAttribute("Id", dbmsId),
            new XElement(a + "ObjectID", FormatObjectId($"{modelId}/DBMS/Shortcut")),
            new XElement(a + "Name", dbmsName), new XElement(a + "Code", dbmsCode));
        modelElement.Add(new XElement(c + "DBMS", shortcut));
        if (dbms is not null)
        {
            shortcut.Add(new XElement(a + "TargetID", dbms.ObjectId), new XElement(a + "TargetClassID", dbmsClassId));
            modelElement.Add(new XElement(c + "TargetModels", new XElement(o + "TargetModel", new XAttribute("Id", NextId()),
                new XElement(a + "ObjectID", FormatObjectId($"{modelId}/DBMS/TargetModel")), new XElement(a + "Name", dbmsName),
                new XElement(a + "Code", dbmsCode), new XElement(a + "TargetModelURL", $"file:///%[XDB]%/{dbms.FileName}"),
                new XElement(a + "TargetModelID", dbms.ObjectId), new XElement(a + "TargetModelClassID", dbmsClassId),
                new XElement(c + "SessionShortcuts", new XElement(o + "Shortcut", new XAttribute("Ref", dbmsId))))));
        }

        // 先分配全部包的 XML 标识，再依父包标识挂载。这样空包和不同分支的同名包也可原样重开。
        var packageIndex = new PhysicalPackageIndex(document);
        foreach (var package in packageIndex.Packages)
        {
            string id = package.Id.StartsWith("path:", StringComparison.Ordinal) ? $"{modelId}/Package/{package.Id}" : package.Id;
            packageElements.Add(package.Id, new XElement(o + "Package", new XAttribute("Id", NextId()),
                new XElement(a + "ObjectID", FormatObjectId(id)), new XElement(a + "Name", package.Name), new XElement(a + "Code", package.Code)));
        }
        XElement CollectionFor(string? packageId, string collection)
        {
            XElement scope = packageId is not null && packageElements.TryGetValue(packageId, out var package) ? package : modelElement;
            if (scope.Element(c + collection) is null) scope.Add(new XElement(c + collection));
            return scope.Element(c + collection)!;
        }
        foreach (var package in packageIndex.Packages)
            CollectionFor(packageIndex.GetParent(package)?.Id, "Packages").Add(packageElements[package.Id]);

        Dictionary<string, string> owners = new(StringComparer.OrdinalIgnoreCase);
        foreach (string owner in document.Schemas.Concat(document.Tables.Select(t => t.Schema))
                     .Concat(document.Views.Select(v => v.Schema)).Concat(document.StoredProcedures.Select(p => p.Schema))
                     .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string userId = NextId();
            owners.Add(owner, userId);
            CollectionFor(null, "Users").Add(new XElement(o + "User", new XAttribute("Id", userId),
                new XElement(a + "ObjectID", FormatObjectId($"{modelId}/User/{owner}")), new XElement(a + "Name", owner), new XElement(a + "Code", owner)));
        }

        // 源文件视图和过程位于模型或物理包。编辑旧文件时，关联列、参数和扩展由 XML 合并器保留。
        foreach (var view in document.Views)
            CollectionFor(view.PackageId, "Views").Add(SqlObject("View", view.Id, view.DisplayName, view.Code,
                view.Schema, view.Comment, "View.SQLQuery", view.SqlQuery));
        foreach (var procedure in document.StoredProcedures)
            CollectionFor(procedure.PackageId, "Procedures").Add(SqlObject("Procedure", procedure.Id,
                procedure.NativeDisplayName ?? procedure.Name, procedure.Name, procedure.Schema, procedure.Comment,
                "Definition", procedure.NativeDefinition ?? $"create procedure [%QUALIFIER%]%PROC% [%PROCPRMS%] as\n{procedure.BodySql}"));

        XElement SqlObject(string type, string id, string name, string code, string owner, string comment, string property, string sql)
        {
            var node = new XElement(o + type, new XAttribute("Id", NextId()), new XElement(a + "ObjectID", FormatObjectId(id)),
                new XElement(a + "Name", name), new XElement(a + "Code", code), new XElement(a + property, sql));
            if (comment.Length > 0) node.Add(new XElement(a + "Comment", comment));
            if (owners.TryGetValue(owner, out var ownerId))
                node.Add(new XElement(c + "Owner", new XElement(o + "User", new XAttribute("Ref", ownerId))));
            return node;
        }

        // 2. 导出物理数据域（Domains）
        if (document.Domains.Count > 0)
        {
            foreach (DataDomain domain in document.Domains)
            {
                string xmlId = NextId();
                domainXmlIds[domain.Id] = xmlId;
                XElement domEl = new(
                    o + "PhysicalDomain",
                    new XAttribute("Id", xmlId),
                    new XElement(a + "ObjectID", FormatObjectId(domain.Id)),
                    new XElement(a + "Name", domain.DisplayName),
                    new XElement(a + "Code", domain.Code),
                    new XElement(a + "DataType", FormatDomainType(domain, document.TargetDialect, profile)));
                if (!string.IsNullOrWhiteSpace(domain.Comment)) domEl.Add(new XElement(a + "Comment", domain.Comment));
                AddTypeParameters(domEl, domain.Length, domain.Precision, domain.Scale);
                new PdmPhysicalTypeHint(domain.LogicalType, domain.Length, domain.Precision, domain.Scale, false).Write(domEl, document.TargetDialect);

                CollectionFor(domain.PackageId, "Domains").Add(domEl);
            }

        }

        // 3. 导出物理表、列与键（Tables）
        if (document.Tables.Count > 0)
        {
            foreach (Table table in document.Tables)
            {
                string tXmlId = NextId();
                tableXmlIds[table.Id] = tXmlId;
                XElement tblEl = new(
                    o + "Table",
                    new XAttribute("Id", tXmlId),
                    new XElement(a + "ObjectID", FormatObjectId(table.SourceObjectId ?? table.Id)),
                    new XElement(a + "Name", table.DisplayName),
                    new XElement(a + "Code", table.Code));
                if (!string.IsNullOrWhiteSpace(table.Comment))
                {
                    tblEl.Add(new XElement(a + "Comment", table.Comment));
                }
                if (table.UsesDefaultSchema != true && !string.IsNullOrWhiteSpace(table.Schema) && owners.TryGetValue(table.Schema, out string? ownerId))
                    tblEl.Add(new XElement(c + "Owner", new XElement(o + "User", new XAttribute("Ref", ownerId))));

                XElement colsCol = new(c + "Columns");
                foreach (Column col in table.Columns)
                {
                    string cXmlId = NextId();
                    columnXmlIds[col.Id] = cXmlId;
                    XElement colEl = new(
                        o + "Column",
                        new XAttribute("Id", cXmlId),
                        new XElement(a + "ObjectID", FormatObjectId(col.SourceObjectId ?? col.Id)),
                        new XElement(a + "Name", col.DisplayName),
                        new XElement(a + "Code", col.Code),
                        new XElement(a + "DataType", FormatPhysicalType(col, document.TargetDialect, profile)));
                    AddTypeParameters(colEl, col.Length, col.Precision, col.Scale);
                    bool preserveType = col.Format(document.TargetDialect) != null || !string.IsNullOrWhiteSpace(col.DialectTypeOverride) || profile?.TypeMappings.Any(m =>
                        m.LogicalType == col.LogicalType && !string.IsNullOrWhiteSpace(m.PhysicalTypeTemplate)) == true;
                    new PdmPhysicalTypeHint(col.LogicalType, col.Length, col.Precision, col.Scale, preserveType).Write(colEl, document.TargetDialect);
                    if (!string.IsNullOrWhiteSpace(col.ComputedExpression))
                        colEl.Add(new XElement(a + "Computed", 1), new XElement(a + "ComputedExpression", col.ComputedExpression));
                    if (!string.IsNullOrWhiteSpace(col.CheckExpression))
                        colEl.Add(new XElement(a + "ServerCheckExpression", col.CheckExpression));
                    if (!col.IsNullable)
                    {
                        colEl.Add(new XElement(a + "Column.Mandatory", "1"));
                    }

                    if (col.IsIdentity)
                    {
                        colEl.Add(new XElement(a + "Identity", "1"));
                    }

                    if (!string.IsNullOrWhiteSpace(col.DefaultValue))
                    {
                        colEl.Add(new XElement(a + "DefaultValue", col.DefaultValue));
                    }

                    if (!string.IsNullOrWhiteSpace(col.Comment))
                    {
                        colEl.Add(new XElement(a + "Comment", col.Comment));
                    }

                    if (!string.IsNullOrWhiteSpace(col.DomainId) && domainXmlIds.TryGetValue(col.DomainId, out string? domRef))
                    {
                        colEl.Add(new XElement(c + "Domain", new XElement(o + "PhysicalDomain", new XAttribute("Ref", domRef))));
                    }

                    colsCol.Add(colEl);
                }

                tblEl.Add(colsCol);

                if (table.Keys.Count > 0)
                {
                    XElement keysCol = new(c + "Keys");
                    string? primaryKeyXmlId = null;
                    foreach (TableKey key in table.Keys)
                    {
                        string kXmlId = NextId();
                        keyXmlIds[key.Id] = kXmlId;
                        if (key.IsPrimary)
                        {
                            primaryKeyXmlId = kXmlId;
                        }

                        XElement keyColsCol = new(c + "Key.Columns");
                        foreach (string colId in key.ColumnIds)
                        {
                            if (columnXmlIds.TryGetValue(colId, out string? cRef))
                            {
                                keyColsCol.Add(new XElement(o + "Column", new XAttribute("Ref", cRef)));
                            }
                        }

                        keysCol.Add(new XElement(
                            o + "Key",
                            new XAttribute("Id", kXmlId),
                            new XElement(a + "ObjectID", FormatObjectId(key.SourceObjectId ?? key.Id)),
                            new XElement(a + "Name", key.Name),
                            new XElement(a + "Code", key.Name),
                            keyColsCol));
                    }

                    tblEl.Add(keysCol);
                    if (primaryKeyXmlId is not null)
                    {
                        tblEl.Add(new XElement(c + "PrimaryKey", new XElement(o + "Key", new XAttribute("Ref", primaryKeyXmlId))));
                    }
                }

                if (table.Indexes.Count > 0)
                {
                    XElement indexes = new(c + "Indexes");
                    foreach (TableIndex index in table.Indexes)
                    {
                        XElement columns = new(c + "IndexColumns");
                        foreach (IndexColumn column in index.Columns)
                        {
                            if (columnXmlIds.TryGetValue(column.ColumnId, out string? columnRef))
                            {
                                columns.Add(new XElement(o + "IndexColumn", new XAttribute("Id", NextId()),
                                    new XElement(a + "Ascending", column.Direction == IndexSortDirection.Descending ? 0 : 1),
                                    new XElement(c + "Column", new XElement(o + "Column", new XAttribute("Ref", columnRef))),
                                    new XElement(c + "Elements", new XElement(o + "Column", new XAttribute("Ref", columnRef)))));
                            }
                        }
                        indexXmlIds[index.Id] = NextId();
                        indexes.Add(new XElement(o + "Index", new XAttribute("Id", indexXmlIds[index.Id]),
                            new XElement(a + "ObjectID", FormatObjectId(index.Id)),
                            new XElement(a + "Name", index.Name), new XElement(a + "Code", index.Name),
                            new XElement(a + "Unique", index.IsUnique ? 1 : 0),
                            index.LinkedKeyId != null && keyXmlIds.TryGetValue(index.LinkedKeyId, out var linkedKey)
                                ? new XElement(c + "LinkedObject", new XElement(o + "Key", new XAttribute("Ref", linkedKey))) : null,
                            string.IsNullOrWhiteSpace(index.Comment) ? null : new XElement(a + "Comment", index.Comment), columns));
                    }
                    tblEl.Add(indexes);
                }
                var triggers = new XElement(c + "Triggers");
                foreach (var trigger in document.Triggers.Where(t => t.TableId == table.Id))
                {
                    triggers.Add(new XElement(o + "Trigger", new XAttribute("Id", NextId()),
                        new XElement(a + "ObjectID", FormatObjectId(trigger.Id)),
                        new XElement(a + "Name", trigger.Name), new XElement(a + "Code", trigger.Name),
                        new XElement(a + "Time", trigger.Timing), new XElement(a + "Event", trigger.Event),
                        new XElement(a + "Definition", trigger.BodySql), new XElement(a + "Comment", trigger.Comment)));
                }
                if (triggers.HasElements) tblEl.Add(triggers);
                CollectionFor(packageIndex.Resolve(table.PackageId, table.PackageName)?.Id, "Tables").Add(tblEl);
            }
        }

        // 4. 导出外键约束（References）
        if (document.ForeignKeys.Count > 0)
        {
            foreach (ForeignKey fk in document.ForeignKeys)
            {
                if (!tableXmlIds.TryGetValue(fk.ParentTableId, out string? parentXmlId)
                    || !tableXmlIds.TryGetValue(fk.ChildTableId, out string? childXmlId))
                {
                    continue;
                }

                string rXmlId = NextId();
                fkXmlIds[fk.Id] = rXmlId;
                XElement refEl = new(
                    o + "Reference",
                    new XAttribute("Id", rXmlId),
                    new XElement(a + "ObjectID", FormatObjectId(fk.SourceObjectId ?? fk.Id)),
                    new XElement(a + "Name", fk.DisplayName),
                    new XElement(a + "Code", fk.ConstraintName),
                    new XElement(a + "ConstraintName", fk.ConstraintName),
                    new XElement(a + "ForeignKeyConstraintName", fk.ConstraintName),
                    string.IsNullOrWhiteSpace(fk.ChildCardinality) ? null : new XElement(a + "Cardinality", fk.ChildCardinality),
                    string.IsNullOrWhiteSpace(fk.Comment) ? null : new XElement(a + "Comment", fk.Comment),
                    new XElement(a + "UpdateConstraint", MapReferentialActionToPdmCode(fk.UpdateAction)),
                    new XElement(a + "DeleteConstraint", MapReferentialActionToPdmCode(fk.DeleteAction)),
                    new XElement(c + "ParentTable", new XElement(o + "Table", new XAttribute("Ref", parentXmlId))),
                    new XElement(c + "ChildTable", new XElement(o + "Table", new XAttribute("Ref", childXmlId))));

                if (!string.IsNullOrWhiteSpace(fk.TargetKeyId) && keyXmlIds.TryGetValue(fk.TargetKeyId, out string? keyRef))
                {
                    refEl.Add(new XElement(c + "ParentKey", new XElement(o + "Key", new XAttribute("Ref", keyRef))));
                }

                else if (fk.TargetIndexId is { } indexId && indexXmlIds.TryGetValue(indexId, out var indexRef))
                {
                    refEl.Add(new XElement(c + "ParentIndex", new XElement(o + "Index", new XAttribute("Ref", indexRef))));
                }

                XElement joinsCol = new(c + "Joins");
                foreach (ForeignKeyColumnPair pair in fk.ColumnPairs)
                {
                    if (columnXmlIds.TryGetValue(pair.ParentColumnId, out string? pColRef)
                        && columnXmlIds.TryGetValue(pair.ChildColumnId, out string? cColRef))
                    {
                        joinsCol.Add(new XElement(
                            o + "ReferenceJoin",
                            new XAttribute("Id", NextId()),
                            new XElement(c + "Object1", new XElement(o + "Column", new XAttribute("Ref", pColRef))),
                            new XElement(c + "Object2", new XElement(o + "Column", new XAttribute("Ref", cColRef)))));
                    }
                }

                if (!fk.UnmappedReference || joinsCol.HasElements) refEl.Add(joinsCol);
                CollectionFor(fk.PackageId, "References").Add(refEl);
            }

        }

        // 5. 导出物理图纸与图形符号（PhysicalDiagrams）
        List<Diagram> physicalDiagrams = document.Diagrams.Where(d => d.Kind == DiagramKind.PhysicalEr).ToList();
        if (physicalDiagrams.Count > 0)
        {
            var defaultDiagram = physicalDiagrams.FirstOrDefault(d => d.Id == document.DefaultDiagramId) ?? physicalDiagrams[0];
            foreach (Diagram diagram in physicalDiagrams)
            {
                XElement symbolsCol = new(c + "Symbols");
                Dictionary<string, string> symXmlIds = new(StringComparer.Ordinal);
                Dictionary<string, string> symbolTypes = new(StringComparer.Ordinal);
                Dictionary<string, TableSymbol> diagramSymbols = new(StringComparer.Ordinal);
                DiagramPoint origin = diagram.PageOrigin ?? new DiagramPoint();

                foreach (var note in diagram.Annotations.Where(n => n.Kind == DiagramAnnotationKind.Note))
                {
                    double x = Math.Round((note.X - origin.X) / PdmCoordinateScale);
                    double y = Math.Round((origin.Y - note.Y) / PdmCoordinateScale);
                    double right = Math.Round((note.X + note.Width - origin.X) / PdmCoordinateScale);
                    double bottom = Math.Round((origin.Y - note.Y - note.Height) / PdmCoordinateScale);
                    symXmlIds[note.Id] = NextId();
                    symbolTypes[note.Id] = "NoteSymbol";
                    symbolsCol.Add(new XElement(o + "NoteSymbol", new XAttribute("Id", symXmlIds[note.Id]),
                        new XElement(a + "ObjectID", FormatObjectId(note.Id)),
                        new XElement(a + "Text", note.Text),
                        new XElement(a + "Rect", FormattableString.Invariant($"(({x},{bottom}),({right},{y}))"))));
                }

                foreach (TableSymbol sym in diagram.TableSymbols)
                {
                    if (!tableXmlIds.TryGetValue(sym.TableId, out string? tRef))
                    {
                        continue;
                    }

                    string tsId = NextId();
                    symXmlIds[sym.Id] = tsId;
                    symbolTypes[sym.Id] = "TableSymbol";
                    diagramSymbols[sym.Id] = sym;

                    // 将画布逻辑坐标逆向换算回 坐标系（Y 轴向上）
                    double left = Math.Round((sym.X - origin.X) / PdmCoordinateScale);
                    double right = Math.Round((sym.X + sym.Width - origin.X) / PdmCoordinateScale);
                    double top = Math.Round((origin.Y - sym.Y) / PdmCoordinateScale);
                    double bottom = Math.Round((origin.Y - sym.Y - sym.Height) / PdmCoordinateScale);
                    string rect = string.Format(CultureInfo.InvariantCulture, "(({0},{1}),({2},{3}))", left, bottom, right, top);

                    symbolsCol.Add(new XElement(
                        o + "TableSymbol",
                        new XAttribute("Id", tsId),
                        new XElement(a + "Rect", rect),
                        new XElement(c + "Object", new XElement(o + "Table", new XAttribute("Ref", tRef)))));
                }

                foreach (ForeignKeySymbol fkSym in diagram.ForeignKeySymbols)
                {
                    if (!fkXmlIds.TryGetValue(fkSym.ForeignKeyId, out string? rRef)
                        || !symXmlIds.TryGetValue(fkSym.SourceTableSymbolId, out string? srcRef)
                        || !symXmlIds.TryGetValue(fkSym.TargetTableSymbolId, out string? dstRef))
                    {
                        continue;
                    }

                    symXmlIds[fkSym.Id] = NextId();
                    symbolTypes[fkSym.Id] = "ReferenceSymbol";
                    XElement referenceSymbol = new(
                        o + "ReferenceSymbol",
                        new XAttribute("Id", symXmlIds[fkSym.Id]),
                        new XElement(c + "SourceSymbol", new XElement(o + "TableSymbol", new XAttribute("Ref", srcRef))),
                        new XElement(c + "DestinationSymbol", new XElement(o + "TableSymbol", new XAttribute("Ref", dstRef))),
                        new XElement(c + "Object", new XElement(o + "Reference", new XAttribute("Ref", rRef))));
                    TableSymbol source = diagramSymbols[fkSym.SourceTableSymbolId];
                    TableSymbol target = diagramSymbols[fkSym.TargetTableSymbolId];
                    DiagramPoint start = new(source.X + source.Width / 2, source.Y + source.Height / 2);
                    DiagramPoint end = new(target.X + target.Width / 2, target.Y + target.Height / 2);
                    List<DiagramPoint> bends = fkSym.BendPoints;
                    if (source.Id == target.Id && bends.Count == 0)
                    {
                        double right = source.X + source.Width + 24;
                        bends = [new(right, start.Y), new(right, source.Y - 24), new(start.X, source.Y - 24)];
                    }
                    DiagramPoint startAnchor = fkSym.SourceAnchor ?? BorderAnchor(source, bends.FirstOrDefault() ?? end);
                    DiagramPoint endAnchor = fkSym.TargetAnchor ?? BorderAnchor(target, bends.LastOrDefault() ?? start);
                    List<DiagramPoint> points = [startAnchor, .. bends, endAnchor];
                    var rawPoints = points.Select(p => (X: Math.Round((p.X - origin.X) / PdmCoordinateScale),
                        Y: Math.Round((origin.Y - p.Y) / PdmCoordinateScale))).ToList();
                    referenceSymbol.AddFirst(new XElement(a + "Rect", FormattableString.Invariant(
                        $"(({rawPoints.Min(p => p.X)},{rawPoints.Min(p => p.Y)}),({rawPoints.Max(p => p.X)},{rawPoints.Max(p => p.Y)}))")),
                        new XElement(a + "ListOfPoints", "(" + string.Join(",", rawPoints.Select(p => FormattableString.Invariant($"({p.X},{p.Y})"))) + ")"));
                    symbolsCol.Add(referenceSymbol);
                }

                foreach (var link in diagram.NoteLinks)
                {
                    if (!symXmlIds.TryGetValue(link.SourceId, out var from) || !symXmlIds.TryGetValue(link.TargetId, out var to)) continue;
                    symbolsCol.Add(new XElement(o + "NoteLinkSymbol", new XAttribute("Id", NextId()),
                        new XElement(a + "ObjectID", FormatObjectId(link.Id)), new XElement(a + "Text", link.Label),
                        new XElement(c + "SourceSymbol", new XElement(o + symbolTypes[link.SourceId], new XAttribute("Ref", from))),
                        new XElement(c + "DestinationSymbol", new XElement(o + symbolTypes[link.TargetId], new XAttribute("Ref", to)))));
                }

                string diagramXmlId = NextId();
                XElement definition = new(
                    o + "PhysicalDiagram",
                    new XAttribute("Id", diagramXmlId),
                    new XElement(a + "ObjectID", FormatObjectId(diagram.Id)),
                    new XElement(a + "Name", diagram.Name),
                    new XElement(a + "Code", string.IsNullOrWhiteSpace(diagram.Code) ? SanitizeCode(diagram.Name) : diagram.Code),
                    string.IsNullOrWhiteSpace(diagram.Description) ? null : new XElement(a + "Comment", diagram.Description));
                AddPageSetup(definition, diagram.PageSetup);
                ErRelationshipNotationXml.Write(definition, diagram);
                definition.Add(symbolsCol);
                CollectionFor(packageIndex.Resolve(diagram.PackageId, diagram.PackageName)?.Id, "PhysicalDiagrams").Add(definition);
                if (diagram == defaultDiagram) modelElement.Add(new XElement(c + "DefaultDiagram",
                    new XElement(o + "PhysicalDiagram", new XAttribute("Ref", diagramXmlId))));
            }
        }

        XElement root = new(
            "Model",
            new XAttribute(XNamespace.Xmlns + "a", a.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "c", c.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "o", o.NamespaceName),
            new XElement(
                o + "RootObject",
                new XAttribute("Id", rootId),
                new XElement(a + "SessionID", Guid.Empty.ToString("D")),
                new XElement(c + "Children", modelElement)));

        StringBuilder sb = new();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        // 源文件根据文件头的模型类型 GUID 和签名选择物理数据模型读入器。
        sb.AppendLine(new XProcessingInstruction("PowerDesigner", string.Join(" ", new XAttribute("AppLocale", "UTF16"),
            new XAttribute("ID", $"{{{modelId}}}"), new XAttribute("Name", document.DisplayName), new XAttribute("Target", dbmsName),
            new XAttribute("Type", "{CDE44E21-9669-11D1-9914-006097355D9B}"), new XAttribute("signature", "PDM_DATA_MODEL_XML"),
            new XAttribute("version", "16.6.6.5643"))).ToString());
        sb.Append(root.ToString(SaveOptions.None));
        return sb.ToString();
    }

    /// <summary>逆向导出页设置，仅写入有值的源文件属性，保留模板文字中的空格与变量。</summary>
    /// <param name="element">物理图纸 XML 元素。</param>
    /// <param name="setup">存于该图纸的纸张、边距与页眉页脚设置。</param>
    internal static void AddPageSetup(XElement element, DiagramPageSetup? setup)
    {
        if (setup is null) return;
        XNamespace a = PdmXmlNamespaces.AttributeNs;
        if (setup.PaperWidth is int width && setup.PaperHeight is int height)
            element.Add(new XElement(a + "PaperSize", FormattableString.Invariant($"({width}, {height})")));
        if (setup.IsLandscape is bool landscape) element.Add(new XElement(a + "PageOrientation", landscape ? 2 : 1));
        if (setup.Margins is { } m) element.Add(new XElement(a + "PageMargins",
            FormattableString.Invariant($"(({m.Left},{m.Top}), ({m.Right},{m.Bottom}))")));
        if (setup.ShowPageDelimiters is bool delimiters) element.Add(new XElement(a + "DisplayPreferences",
            "[DisplayPreferences\\General]\nShow Page Delimiter=" + (delimiters ? "Yes" : "No")));
        if (setup.HeaderTemplate is string header) element.Add(new XElement(a + "PageHeaderTemplate", header));
        if (setup.FooterTemplate is string footer) element.Add(new XElement(a + "PageFooterTemplate", footer));
        if (setup.PageNumberTemplate is string page) element.Add(new XElement(a + "PageNumberTemplate", page));
    }

    /// <summary>以表框中心朝相邻折点作射线，取与方框边界的交点作为文件里必须显式保存的连接端点。</summary>
    /// <param name="symbol">起始或终止表框。</param>
    /// <param name="toward">相邻折点或对面表框的中心点。</param>
    /// <returns>表框边缘上的画布坐标。</returns>
    private static DiagramPoint BorderAnchor(TableSymbol symbol, DiagramPoint toward)
    {
        double x = symbol.X + symbol.Width / 2, y = symbol.Y + symbol.Height / 2;
        double dx = toward.X - x, dy = toward.Y - y;
        double k = Math.Max(Math.Abs(dx) / Math.Max(1, symbol.Width / 2), Math.Abs(dy) / Math.Max(1, symbol.Height / 2));
        return k == 0 ? new DiagramPoint(x + symbol.Width / 2, y) : new DiagramPoint(x + dx / k, y + dy / k);
    }

    /// <summary>保留源文件 GUID，或将历史工程中的字符串稳定标识映射为可重复导出的源文件格式 GUID。</summary>
    /// <param name="id">来源对象标识或工作台稳定标识。</param>
    /// <returns>带连字符的大写 ObjectID。</returns>
    internal static string FormatObjectId(string id)
    {
        if (!Guid.TryParse(id, out Guid guid))
            guid = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(id)).AsSpan(0, 16));
        return guid.ToString("D").ToUpperInvariant();
    }

    /// <summary>将工作台长度/总位数/小数位写回源文件的 Length 与 Precision 属性。</summary>
    private static void AddTypeParameters(XElement element, int? length, int? precision, int? scale)
    {
        string declaration = element.Element(PdmXmlNamespaces.AttributeNs + "DataType")!.Value.Trim();
        int start = declaration.IndexOf('(');
        int end = declaration.IndexOf(')', start + 1);
        if (start >= 0 && end > start)
        {
            string[] parts = declaration[(start + 1)..end].Split(',', StringSplitOptions.TrimEntries);
            if (int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var size))
                element.Add(new XElement(PdmXmlNamespaces.AttributeNs + "Length", size));
            if (parts.Length == 2 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var decimals))
                element.Add(new XElement(PdmXmlNamespaces.AttributeNs + "Precision", decimals));
        }
        else if (declaration.ToUpperInvariant() is "NUMERIC" or "DECIMAL" or "NUMBER")
        {
            if (precision is not null) element.Add(new XElement(PdmXmlNamespaces.AttributeNs + "Length", precision));
            if (scale is not null) element.Add(new XElement(PdmXmlNamespaces.AttributeNs + "Precision", scale));
        }
        else if (length is not null && declaration.ToUpperInvariant() is "CHAR" or "NCHAR" or "VARCHAR" or "NVARCHAR"
            or "VARCHAR2" or "NVARCHAR2" or "VARGRAPHIC" or "BINARY" or "VARBINARY")
            element.Add(new XElement(PdmXmlNamespaces.AttributeNs + "Length", length));
    }

    /// <summary>域的源类型与当前编辑值仍一致时保留原始写法，修改逻辑类型或尺寸后按新值生成。</summary>
    private string FormatDomainType(DataDomain domain, DatabaseDialectKind dialect, DbmsProfile? profile)
    {
        if ((domain.RawTypeDialect is null || domain.RawTypeDialect == dialect) && !string.IsNullOrWhiteSpace(domain.RawDataType))
        {
            var original = PdmTwoPassImporter.MapPdmDataType(domain.RawDataType, domain.Precision ?? domain.Length, domain.Scale, dialect);
            bool unchanged = domain.RawTypeSignature is not null ? domain.RawTypeSignature == domain.GetTypeSignature()
                : original.Type == domain.LogicalType && original.Length == domain.Length && original.Precision == domain.Precision && original.Scale == domain.Scale;
            if (unchanged) return domain.RawDataType;
        }
        return FormatPhysicalType(new Column { LogicalType = domain.LogicalType, Length = domain.Length, Precision = domain.Precision, Scale = domain.Scale }, dialect, profile);
    }

    /// <summary>
    /// 格式化数据库方言在 XML 中的显示名。
    /// </summary>
    /// <param name="dialect">数据库方言。</param>
    /// <param name="version">方言版本。</param>
    /// <returns>DBMS 显示名称。</returns>
    private static string FormatDbmsDisplayName(DatabaseDialectKind dialect, string version)
    {
        return dialect switch
        {
            DatabaseDialectKind.PostgreSql => $"PostgreSQL {version}",
            DatabaseDialectKind.MySql => $"MySQL {version}",
            DatabaseDialectKind.SqlAnywhere => $"SAP SQL Anywhere {version}",
            DatabaseDialectKind.Oracle => $"Oracle Version {version}",
            DatabaseDialectKind.Db2 => $"IBM DB2 Version {version} for Linux, UNIX, and Windows",
            DatabaseDialectKind.SapHana => $"SAP HANA {version} Database",
            DatabaseDialectKind.Sqlite => $"SQLite {version}",
            _ => $"Microsoft SQL Server {version}"
        };
    }

    /// <summary>
    /// 格式化数据库方言在 XML 中的代码标识。
    /// </summary>
    /// <param name="dialect">数据库方言。</param>
    /// <param name="version">方言版本。</param>
    /// <returns>DBMS 代码。</returns>
    private static string FormatDbmsCode(DatabaseDialectKind dialect, string version)
    {
        return dialect switch
        {
            DatabaseDialectKind.PostgreSql => "PGSQL",
            DatabaseDialectKind.MySql => "MYSQL",
            DatabaseDialectKind.SqlAnywhere => $"SYASA{version}",
            DatabaseDialectKind.Oracle => $"ORA{version}",
            DatabaseDialectKind.Db2 => $"DB2LUW{version}",
            DatabaseDialectKind.SapHana => $"SAPHANA{version}",
            DatabaseDialectKind.Sqlite => $"SQLITE{version}",
            _ => $"MSSQLSRV{version}"
        };
    }

    /// <summary>默认物理类型来自 DDL provider，自定义列和资源映射保留原大小写及引号。</summary>
    private string FormatPhysicalType(Column column, DatabaseDialectKind dialect, DbmsProfile? profile)
    {
        string type = _types.FormatColumnType(dialect, column, profile);
        if (type.StartsWith('[') || !string.IsNullOrWhiteSpace(column.DialectTypeOverride) || profile?.TypeMappings.Any(m =>
            m.LogicalType == column.LogicalType && !string.IsNullOrWhiteSpace(m.PhysicalTypeTemplate)) == true) return type;
        // SQL Anywhere 原生 PDM 用 numeric(p) 表示显式零位小数，用 long varchar 表示无界长文本。
        if (dialect == DatabaseDialectKind.SqlAnywhere)
        {
            if (column.LogicalType == LogicalDataType.Text) return "long varchar";
            if (column.LogicalType == LogicalDataType.Decimal && column.Precision is int precision && (column.Scale ?? 0) == 0)
                return FormattableString.Invariant($"numeric({precision})");
        }
        return type.ToLowerInvariant().Replace(", ", ",", StringComparison.Ordinal);
    }

    /// <summary>
    /// 将引用完整性动作映射为 约束整数代码。
    /// </summary>
    /// <param name="action">引用动作。</param>
    /// <returns>约束代码字符串。</returns>
    private static string MapReferentialActionToPdmCode(ReferentialAction action)
    {
        return action switch
        {
            ReferentialAction.Restrict => "1",
            ReferentialAction.Cascade => "2",
            ReferentialAction.SetNull => "3",
            ReferentialAction.SetDefault => "4",
            _ => "0"
        };
    }

    /// <summary>
    /// 清理名称为合法的 PDM Code 标识符。
    /// </summary>
    /// <param name="raw">原始文本。</param>
    /// <returns>规范化的 Code。</returns>
    private static string SanitizeCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "MODEL";
        }

        StringBuilder sb = new();
        foreach (char ch in raw.Trim())
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_');
        }

        return sb.Length > 0 ? sb.ToString() : "MODEL";
    }
}
