using Modeling.Application.Commands;
using Modeling.Application.Diagnostics;
using Modeling.Application.Diff;
using Modeling.Application.Transform;
using Modeling.Application.Validation;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Configuration;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.Domain.Extensions;
using Modeling.Domain.Glossary;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Requirements;
using Modeling.Domain.Shared;
using Modeling.Domain.Versioning;
using Modeling.Domain.XmlSchema;

namespace Modeling.Application.Sessions;

/// <summary>
/// 管理当前活动模型文档的编辑会话、撤销/重做命令堆栈、脏状态标记及结构化用例操作。
/// </summary>
public sealed partial class DocumentSession
{
    private readonly Stack<IModelCommand> _undoStack = new();
    private readonly Stack<IModelCommand> _redoStack = new();
    // 初始版本没有对应命令，单独标识它，避免与从未保存过的模型（null）混淆。
    private object _initialVersion = new();
    private object? _savedVersion;

    /// <summary>当前撤销位置的标识。撤销后再重做会回到相同位置，即使文档副本已经更换。</summary>
    private object CurrentVersion => _undoStack.TryPeek(out var command) ? command : _initialVersion;

    /// <summary>
    /// 使用初始模型文档初始化文档会话。
    /// </summary>
    /// <param name="initialDocument">初始加载或新建的模型文档。</param>
    public DocumentSession(ModelDocument initialDocument) : this(initialDocument, isNew: false) { }

    /// <summary>建立独立编辑会话，新建或生成的模型在首次保存前始终需要关闭确认。</summary>
    /// <param name="initialDocument">作为撤销起点的模型，构造时复制以隔离外部变更。</param>
    /// <param name="isNew">仅在模型尚无已保存版本时为真，不向撤销栈添加虚拟命令。</param>
    /// <exception cref="ArgumentNullException">未提供初始模型时抛出。</exception>
    public DocumentSession(ModelDocument initialDocument, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(initialDocument);
        Document = initialDocument.Clone();
        EnsureAtLeastOneDiagram(Document);
        _savedVersion = isNew ? null : _initialVersion;
    }

    /// <summary>
    /// 当当前文档发生任何命令执行、撤销、重做或重新加载时触发。
    /// </summary>
    public event EventHandler? DocumentChanged;

    /// <summary>
    /// 获取当前会话持有的活动模型文档实例。
    /// </summary>
    public ModelDocument Document { get; private set; }

    /// <summary>当前角色是否仅可查看模型，供界面在进入变更流程前显示与会话一致的权限反馈。</summary>
    public bool IsReadOnly => string.Equals(Document.CurrentUserRole, "Reviewer", StringComparison.OrdinalIgnoreCase);

    /// <summary>只读角色的拒绝原因，供会话异常与界面确认消息共用。</summary>
    public const string ReadOnlyMessage = "当前仓库角色为只读评审者（Reviewer），禁止修改模型。请切换至 Architect 或 Admin 角色后再编辑。";

    /// <summary>
    /// 获取当前文档关联的本地保存路径（浏览器端或尚未保存的新建文档为 <c>null</c>）。
    /// </summary>
    public string? FilePath { get; private set; }

    /// <summary>
    /// 获取自上次保存或加载以来文档是否存在未保存变更。
    /// </summary>
    public bool IsDirty => !ReferenceEquals(_savedVersion, CurrentVersion);

    /// <summary>
    /// 获取当前是否可执行撤销操作。
    /// </summary>
    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>
    /// 获取当前是否可执行重做操作。
    /// </summary>
    public bool CanRedo => _redoStack.Count > 0;

    /// <summary>
    /// 获取栈顶待撤销命令的中文描述；无可用撤销命令时返回 <c>null</c>。
    /// </summary>
    public string? UndoDescription => _undoStack.Count > 0 ? _undoStack.Peek().Description : null;

    /// <summary>
    /// 获取栈顶待重做命令的中文描述；无可用重做命令时返回 <c>null</c>。
    /// </summary>
    public string? RedoDescription => _redoStack.Count > 0 ? _redoStack.Peek().Description : null;

    /// <summary>
    /// 用全新的模型文档替换当前会话内容，清空撤销/重做栈并重置脏标记。
    /// </summary>
    /// <param name="document">新加载或新建的模型文档。</param>
    /// <param name="filePath">可选的关联文件路径。</param>
    public void LoadDocument(ModelDocument document, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        Document = document.Clone();
        EnsureAtLeastOneDiagram(Document);
        FilePath = filePath;
        _savedVersion = _initialVersion = new object();
        _undoStack.Clear();
        _redoStack.Clear();
        OnDocumentChanged();
    }

    /// <summary>
    /// 以一条可撤销的批量导入命令整体替换当前文档内容（支持撤销回导入前的文档）。
    /// </summary>
    /// <param name="importedDocument">导入得到的模型文档。</param>
    /// <param name="description">导入命令描述。</param>
    public void ApplyImportedDocument(ModelDocument importedDocument, string description)
    {
        ArgumentNullException.ThrowIfNull(importedDocument);
        ModelDocument target = importedDocument.Clone();
        EnsureAtLeastOneDiagram(target);

        SnapshotModelCommand command = new(description, Document, target);
        CommitCommand(command);
    }

    /// <summary>
    /// 标记当前文档已完成保存，更新关联路径并清除未保存脏标记。
    /// </summary>
    /// <param name="filePath">保存成功的文件路径；浏览器下载场景可传 <c>null</c>。</param>
    public void MarkSaved(string? filePath = null) => MarkVersionSaved(CurrentVersion, filePath);

    /// <summary>在启动异步写入前记录文档所在的撤销位置，不改变当前保存状态。</summary>
    /// <returns>写入成功后在会话线程调用一次，传入保存路径或空值。写入失败或取消时丢弃此回调。</returns>
    public Action<string?> CaptureSavePoint()
    {
        var initial = _initialVersion;
        var version = CurrentVersion;
        return path =>
        {
            // 写入期间允许继续编辑或撤销，但加载其他模型后旧回调不能改写新模型的路径和保存点。
            if (ReferenceEquals(initial, _initialVersion)) MarkVersionSaved(version, path);
        };
    }

    /// <summary>将已写入的版本登记为保存点，通知界面按当前撤销位置重新计算未保存标记。</summary>
    /// <param name="version">开始保存时的初始版本标识或撤销栈顶命令。</param>
    /// <param name="filePath">新的本地文件路径，为空则沿用原有路径。</param>
    private void MarkVersionSaved(object version, string? filePath)
    {
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            FilePath = filePath;
        }

        _savedVersion = version;
        OnDocumentChanged();
    }

    /// <summary>
    /// 以原子可撤销命令的方式对当前文档副本执行自定义变更逻辑。若当前角色为只读 <c>Reviewer</c>，将阻止写入并抛出 <see cref="InvalidOperationException"/>。
    /// </summary>
    /// <param name="description">面向用户的命令中文描述。</param>
    /// <param name="mutator">作用于工作副本的变更委托。</param>
    public void ExecuteEdit(string description, Action<ModelDocument> mutator)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(mutator);

        if (IsReadOnly)
        {
            throw new InvalidOperationException(ReadOnlyMessage);
        }

        ModelDocument workingCopy = Document.Clone();
        mutator(workingCopy);
        EnsureAtLeastOneDiagram(workingCopy);

        SnapshotModelCommand command = new(description, Document, workingCopy);
        CommitCommand(command);
    }

    /// <summary>
    /// 撤销最近一次执行的编辑命令，并推入重做堆栈。
    /// </summary>
    /// <returns>若成功撤销则返回 <c>true</c>，栈为空时返回 <c>false</c>。</returns>
    public bool Undo()
    {
        if (_undoStack.Count == 0)
        {
            return false;
        }

        IModelCommand command = _undoStack.Pop();
        Document = command.Undo(Document);
        _redoStack.Push(command);
        OnDocumentChanged();
        return true;
    }

    /// <summary>
    /// 重做最近一次被撤销的编辑命令，并重新压回撤销堆栈。
    /// </summary>
    /// <returns>若成功重做则返回 <c>true</c>，栈为空时返回 <c>false</c>。</returns>
    public bool Redo()
    {
        if (_redoStack.Count == 0)
        {
            return false;
        }

        IModelCommand command = _redoStack.Pop();
        Document = command.Execute(Document);
        _undoStack.Push(command);
        OnDocumentChanged();
        return true;
    }

    /// <summary>
    /// 新增一张物理表（默认附带自增主键列），并自动在指定图纸中摆放其图形符号。
    /// </summary>
    /// <param name="displayName">表显示名称。</param>
    /// <param name="code">数据库表标识符。</param>
    /// <param name="schema">所属数据库架构名。</param>
    /// <param name="diagramId">要放置符号的目标图纸标识（为空则默认放置到首张图纸）。</param>
    /// <param name="x">符号初始横坐标。</param>
    /// <param name="y">符号初始纵坐标。</param>
    /// <returns>新建物理表的稳定标识。</returns>
    public string AddTable(string displayName, string code, string schema, string? diagramId, double x, double y)
    {
        string tableId = Guid.NewGuid().ToString("N");
        string pkColumnId = Guid.NewGuid().ToString("N");

        ExecuteEdit($"新建表 {code}", doc =>
        {
            if (!string.IsNullOrWhiteSpace(schema) && !doc.Schemas.Contains(schema, StringComparer.OrdinalIgnoreCase))
            {
                doc.Schemas.Add(schema);
            }

            Table table = new()
            {
                Id = tableId,
                Schema = schema,
                DisplayName = displayName,
                Code = code,
                Columns =
                [
                    new Column
                    {
                        Id = pkColumnId,
                        DisplayName = "主键标识",
                        Code = "Id",
                        LogicalType = LogicalDataType.BigInteger,
                        IsNullable = false,
                        IsIdentity = true,
                        Comment = "表主键"
                    }
                ],
                Keys =
                [
                    new TableKey
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = $"PK_{code}",
                        IsPrimary = true,
                        ColumnIds = [pkColumnId]
                    }
                ]
            };

            doc.Tables.Add(table);

            Diagram? targetDiagram = string.IsNullOrWhiteSpace(diagramId)
                ? doc.Diagrams.FirstOrDefault()
                : doc.FindDiagram(diagramId);

            targetDiagram?.TableSymbols.Add(new TableSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                TableId = tableId,
                X = x,
                Y = y,
                Width = 248,
                Height = 128,
                AccentColor = "#1677FF"
            });
        });

        return tableId;
    }

    /// <summary>
    /// 更新物理表的显示名、数据库标识符、架构及注释；稳定 ID 保持不变，关联外键与图纸符号自动保持一致。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="displayName">新显示名。</param>
    /// <param name="code">新数据库标识符。</param>
    /// <param name="schema">新所属架构。</param>
    /// <param name="comment">新注释说明。</param>
    public void UpdateTableMetadata(string tableId, string displayName, string code, string schema, string comment)
    {
        ExecuteEdit($"更新表属性 {code}", doc =>
        {
            Table? table = doc.FindTable(tableId);
            if (table is null)
            {
                return;
            }

            table.DisplayName = displayName;
            table.Code = code;
            if (!string.Equals(table.Schema, schema, StringComparison.OrdinalIgnoreCase))
                table.UsesDefaultSchema = string.IsNullOrWhiteSpace(schema);
            table.Schema = schema;
            table.Comment = comment;

            if (!string.IsNullOrWhiteSpace(schema) && !doc.Schemas.Contains(schema, StringComparer.OrdinalIgnoreCase))
            {
                doc.Schemas.Add(schema);
            }
        });
    }

    /// <summary>一次提交表属性页的常规字段与有序列，并在同一步撤销中保留关联对象与图纸。</summary>
    /// <param name="tableId">正在编辑的表稳定标识。</param>
    /// <param name="displayName">业务名称。</param>
    /// <param name="code">数据库代码。</param>
    /// <param name="schema">所有者架构。</param>
    /// <param name="comment">业务注释。</param>
    /// <param name="columns">确认后的有序列，已有列保留原稳定标识。</param>
    public void UpdateTableProperties(string tableId, string displayName, string code, string schema, string comment, IReadOnlyList<Column> columns)
        => UpdateTableProperties(tableId, displayName, code, schema, comment, columns, null, null);

    /// <summary>在一次可撤销变更内提交表、列、键和索引，保留外键映射和复合列顺序。</summary>
    public void UpdateTableProperties(string tableId, string displayName, string code, string schema, string comment,
        IReadOnlyList<Column> columns, IReadOnlyList<TableKey>? keys, IReadOnlyList<TableIndex>? indexes)
        => UpdateTableProperties(tableId, displayName, code, schema, comment, columns, keys, indexes,
            null, null, null, null, null, false);

    /// <summary>在一次可撤销变更内提交表常规属性、列、键、索引、物理存储选项（包/表空间/分区/CHECK约束）及附着触发器。</summary>
    /// <param name="tableId">物理表稳定标识。</param>
    /// <param name="displayName">业务显示名称。</param>
    /// <param name="code">数据库表标识符。</param>
    /// <param name="schema">所属架构或所有者。</param>
    /// <param name="comment">业务注释。</param>
    /// <param name="columns">确认后的有序列集合。</param>
    /// <param name="keys">可选键约束集合。</param>
    /// <param name="indexes">可选物理索引集合。</param>
    /// <param name="packageName">可选所属模型包路径。</param>
    /// <param name="tablespace">可选物理表空间名。</param>
    /// <param name="partitionClause">可选表分区子句。</param>
    /// <param name="checkConstraints">可选表级 CHECK 约束集合。</param>
    /// <param name="tableTriggers">可选附着在此表上的触发器集合。</param>
    /// <param name="applyExtendedOptions">为真时应用包、表空间、分区、检查约束与触发器变更。</param>
    public void UpdateTableProperties(
        string tableId,
        string displayName,
        string code,
        string schema,
        string comment,
        IReadOnlyList<Column> columns,
        IReadOnlyList<TableKey>? keys,
        IReadOnlyList<TableIndex>? indexes,
        string? packageName,
        string? tablespace,
        string? partitionClause,
        IReadOnlyList<CheckConstraint>? checkConstraints,
        IReadOnlyList<DatabaseTrigger>? tableTriggers,
        bool applyExtendedOptions = true,
        IReadOnlyDictionary<string, (string? SourceTableId, Column Definition)>? domainBindings = null)
    {
        ExecuteEdit($"更新表属性 {code}", doc =>
        {
            Table table = doc.FindTable(tableId) ?? throw new InvalidOperationException("待编辑的表已不存在。");
            int oldCount = table.Columns.Count;
            var retainedIds = columns.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var removed in table.Columns.Where(c => !retainedIds.Contains(c.Id)))
            {
                RemoveColumnReferences(doc, table, removed.Id);
            }
            table.DisplayName = displayName;
            table.Code = code;
            if (!string.Equals(table.Schema, schema, StringComparison.OrdinalIgnoreCase))
                table.UsesDefaultSchema = string.IsNullOrWhiteSpace(schema);
            table.Schema = schema;
            table.Comment = comment;
            table.Columns = columns.Select(c => c.Clone()).ToList();
            if (domainBindings != null)
                foreach (var (id, binding) in domainBindings)
                    BindColumnDomain(doc, table.Columns.Single(c => c.Id == id), binding.SourceTableId, binding.Definition);
            if (keys is not null)
            {
                foreach (ForeignKey reference in doc.ForeignKeys.Where(f => f.ParentTableId == tableId))
                {
                    TableKey? previous = table.Keys.FirstOrDefault(k => k.Id == reference.TargetKeyId);
                    if (previous is null) continue;
                    TableKey? replacement = keys.FirstOrDefault(k => k.Id == previous.Id);
                    if (replacement is null)
                        throw new InvalidOperationException($"键“{previous.Name}”被外键“{reference.ConstraintName}”引用。请先修改或删除该外键。");
                    if (previous.ColumnIds.SequenceEqual(replacement.ColumnIds)) continue;
                    var ordered = replacement.ColumnIds.Select(id => reference.ColumnPairs.FirstOrDefault(pair => pair.ParentColumnId == id)).ToList();
                    if (ordered.Any(pair => pair == null) || ordered.Count != reference.ColumnPairs.Count)
                        throw new InvalidOperationException($"键“{previous.Name}”与外键“{reference.ConstraintName}”的列映射不匹配。请先处理该外键的关联。");
                    reference.ColumnPairs = ordered.Select(pair => pair!).ToList();
                }
                table.Keys = keys.Select(k => k.Clone()).ToList();
            }
            if (indexes is not null) table.Indexes = indexes.Select(i => i.Clone()).ToList();
            if (applyExtendedOptions)
            {
                table.AssignPackagePath(packageName);
                table.Tablespace = string.IsNullOrWhiteSpace(tablespace) ? null : tablespace.Trim();
                table.PartitionClause = string.IsNullOrWhiteSpace(partitionClause) ? null : partitionClause.Trim();
                if (checkConstraints is not null)
                {
                    table.CheckConstraints = checkConstraints.Select(c => c.Clone()).ToList();
                }
                if (tableTriggers is not null)
                {
                    doc.Triggers.RemoveAll(t => string.Equals(t.TableId, tableId, StringComparison.Ordinal));
                    foreach (DatabaseTrigger trig in tableTriggers)
                    {
                        DatabaseTrigger copy = trig.Clone();
                        copy.TableId = tableId;
                        doc.Triggers.Add(copy);
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(schema) && !doc.Schemas.Contains(schema, StringComparer.OrdinalIgnoreCase))
                doc.Schemas.Add(schema);
            if (columns.Count != oldCount) ResizeSymbolsForTable(doc, table);
        });
    }

    /// <summary>
    /// 在删除物理表前分析并列出全部受影响的外键约束与跨图纸图形符号，供用户确认。
    /// </summary>
    /// <param name="tableId">待分析的表稳定标识。</param>
    /// <returns>受影响对象清单。</returns>
    public TableDeletionImpact AnalyzeTableDeletion(string tableId)
    {
        Table? table = Document.FindTable(tableId);
        TableDeletionImpact impact = new()
        {
            TableId = tableId,
            TableLabel = table is null ? tableId : $"{table.DisplayName} ({table.GetQualifiedCode()})"
        };

        if (table is null)
        {
            return impact;
        }

        foreach (ForeignKey fk in Document.ForeignKeys)
        {
            if (string.Equals(fk.ParentTableId, tableId, StringComparison.Ordinal)
                || string.Equals(fk.ChildTableId, tableId, StringComparison.Ordinal))
            {
                impact.AffectedForeignKeys.Add($"{fk.ConstraintName} ({fk.DisplayName})");
            }
        }

        foreach (Diagram diagram in Document.Diagrams)
        {
            int count = diagram.TableSymbols.Count(sym => string.Equals(sym.TableId, tableId, StringComparison.Ordinal));
            if (count > 0)
            {
                impact.AffectedSymbols.Add($"图纸“{diagram.Name}”中的 {count} 个表符号");
            }
        }

        return impact;
    }

    /// <summary>
    /// 删除指定物理表并级联清理其关联外键与各图纸中的图形符号，整体作为一条可撤销命令记录。
    /// </summary>
    /// <param name="tableId">待删除表的稳定标识。</param>
    public void DeleteTable(string tableId, bool deleteSharedNotes = false)
    {
        Table? existing = Document.FindTable(tableId);
        if (existing is null)
        {
            return;
        }

        ExecuteEdit($"删除表 {existing.Code}", doc =>
        {
            doc.Tables.RemoveAll(t => string.Equals(t.Id, tableId, StringComparison.Ordinal));

            HashSet<string> removedFkIds = doc.ForeignKeys
                .Where(fk => string.Equals(fk.ParentTableId, tableId, StringComparison.Ordinal)
                    || string.Equals(fk.ChildTableId, tableId, StringComparison.Ordinal))
                .Select(fk => fk.Id)
                .ToHashSet(StringComparer.Ordinal);

            doc.ForeignKeys.RemoveAll(fk => removedFkIds.Contains(fk.Id));

            foreach (Diagram diagram in doc.Diagrams)
            {
                HashSet<string> removedSymbolIds = diagram.TableSymbols
                    .Where(sym => string.Equals(sym.TableId, tableId, StringComparison.Ordinal))
                    .Select(sym => sym.Id)
                    .ToHashSet(StringComparer.Ordinal);

                diagram.TableSymbols.RemoveAll(sym => removedSymbolIds.Contains(sym.Id));
                var connections = diagram.ForeignKeySymbols.Where(sym => removedFkIds.Contains(sym.ForeignKeyId)
                    || removedSymbolIds.Contains(sym.SourceTableSymbolId) || removedSymbolIds.Contains(sym.TargetTableSymbolId))
                    .Select(sym => sym.Id).ToHashSet();
                diagram.ForeignKeySymbols.RemoveAll(sym => connections.Contains(sym.Id));
                RemoveConnectionNotes(diagram, connections, deleteSharedNotes);
                diagram.NoteLinks.RemoveAll(l => removedSymbolIds.Contains(l.SourceId) || removedSymbolIds.Contains(l.TargetId));
            }
        });
    }

    /// <summary>
    /// 向指定物理表末尾追加一个新列。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="column">待添加的列定义。</param>
    public void AddColumn(string tableId, Column column)
    {
        ArgumentNullException.ThrowIfNull(column);
        ExecuteEdit($"添加列 {column.Code}", doc =>
        {
            Table? table = doc.FindTable(tableId);
            if (table is null)
            {
                return;
            }

            table.Columns.Add(column.Clone());
            ResizeSymbolsForTable(doc, table);
        });
    }

    /// <summary>
    /// 更新指定物理表内已有列的属性配置。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="updatedColumn">更新后的列定义（按稳定 ID 匹配）。</param>
    public void UpdateColumn(string tableId, Column updatedColumn)
    {
        ArgumentNullException.ThrowIfNull(updatedColumn);
        ExecuteEdit($"编辑列 {updatedColumn.Code}", doc =>
        {
            Table? table = doc.FindTable(tableId);
            if (table is null)
            {
                return;
            }

            int index = table.Columns.FindIndex(col => string.Equals(col.Id, updatedColumn.Id, StringComparison.Ordinal));
            if (index >= 0)
            {
                table.Columns[index] = updatedColumn.Clone();
            }
        });
    }

    /// <summary>
    /// 删除物理表中的指定列，并清理该列在键、索引与外键配对中的引用。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="columnId">待删除列的稳定标识。</param>
    public void DeleteColumn(string tableId, string columnId)
    {
        ExecuteEdit("删除列", doc =>
        {
            Table? table = doc.FindTable(tableId);
            if (table is null)
            {
                return;
            }

            table.Columns.RemoveAll(col => string.Equals(col.Id, columnId, StringComparison.Ordinal));
            RemoveColumnReferences(doc, table, columnId);
            ResizeSymbolsForTable(doc, table);
        });
    }

    /// <summary>从同一文档副本中的键、索引、外键配对清除已删除的列，保持属性页与检查器删除行为一致。</summary>
    private static void RemoveColumnReferences(ModelDocument doc, Table table, string columnId)
    {
        foreach (TableKey key in table.Keys)
            key.ColumnIds.RemoveAll(id => string.Equals(id, columnId, StringComparison.Ordinal));
        foreach (TableIndex idx in table.Indexes)
            idx.Columns.RemoveAll(ic => string.Equals(ic.ColumnId, columnId, StringComparison.Ordinal));
        foreach (ForeignKey fk in doc.ForeignKeys)
            fk.ColumnPairs.RemoveAll(pair => string.Equals(pair.ParentColumnId, columnId, StringComparison.Ordinal)
                || string.Equals(pair.ChildColumnId, columnId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 上移或下移表内列的排列顺序。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="columnId">待移动列的稳定标识。</param>
    /// <param name="delta">移动偏移（-1 上移，+1 下移）。</param>
    public void MoveColumn(string tableId, string columnId, int delta)
    {
        ExecuteEdit("调整列顺序", doc =>
        {
            Table? table = doc.FindTable(tableId);
            if (table is null)
            {
                return;
            }

            int index = table.Columns.FindIndex(col => string.Equals(col.Id, columnId, StringComparison.Ordinal));
            int targetIndex = index + delta;
            if (index < 0 || targetIndex < 0 || targetIndex >= table.Columns.Count)
            {
                return;
            }

            Column item = table.Columns[index];
            table.Columns.RemoveAt(index);
            table.Columns.Insert(targetIndex, item);
        });
    }

    /// <summary>
    /// 切换指定列是否加入表的主键约束（支持构造复合主键，加入主键时自动置为不可空）。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="columnId">目标列稳定标识。</param>
    public void TogglePrimaryKeyColumn(string tableId, string columnId)
    {
        ExecuteEdit("切换主键列", doc =>
        {
            Table? table = doc.FindTable(tableId);
            Column? column = table?.FindColumn(columnId);
            if (table is null || column is null)
            {
                return;
            }

            TableKey? pk = table.GetPrimaryKey();
            if (pk is null)
            {
                pk = new TableKey
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = $"PK_{table.Code}",
                    IsPrimary = true
                };
                table.Keys.Insert(0, pk);
            }

            if (pk.ColumnIds.Contains(columnId))
            {
                pk.ColumnIds.Remove(columnId);
                if (pk.ColumnIds.Count == 0)
                {
                    table.Keys.Remove(pk);
                }
            }
            else
            {
                column.IsNullable = false;
                pk.ColumnIds.Add(columnId);
            }
        });
    }

    /// <summary>
    /// 新增或更新表的候选键约束（主键或唯一约束）。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="key">键约束对象。</param>
    public void AddOrUpdateKey(string tableId, TableKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        ExecuteEdit($"保存键约束 {key.Name}", doc =>
        {
            Table? table = doc.FindTable(tableId);
            if (table is null)
            {
                return;
            }

            if (key.IsPrimary)
            {
                // 确保表内最多只有一个主键约束
                foreach (TableKey other in table.Keys.Where(k => !string.Equals(k.Id, key.Id, StringComparison.Ordinal)))
                {
                    other.IsPrimary = false;
                }

                foreach (string colId in key.ColumnIds)
                {
                    Column? pkCol = table.FindColumn(colId);
                    if (pkCol is not null)
                    {
                        pkCol.IsNullable = false;
                    }
                }
            }

            int index = table.Keys.FindIndex(k => string.Equals(k.Id, key.Id, StringComparison.Ordinal));
            if (index >= 0)
            {
                table.Keys[index] = key.Clone();
            }
            else
            {
                table.Keys.Add(key.Clone());
            }
        });
    }

    /// <summary>
    /// 删除表的指定候选键约束。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="keyId">待删除键稳定标识。</param>
    public void DeleteKey(string tableId, string keyId)
    {
        ExecuteEdit("删除键约束", doc =>
        {
            Table? table = doc.FindTable(tableId);
            table?.Keys.RemoveAll(k => string.Equals(k.Id, keyId, StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// 新增或更新表的物理索引定义。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="indexDef">物理索引对象。</param>
    public void AddOrUpdateIndex(string tableId, TableIndex indexDef)
    {
        ArgumentNullException.ThrowIfNull(indexDef);
        ExecuteEdit($"保存物理索引 {indexDef.Name}", doc =>
        {
            Table? table = doc.FindTable(tableId);
            if (table is null)
            {
                return;
            }

            int existingIdx = table.Indexes.FindIndex(i => string.Equals(i.Id, indexDef.Id, StringComparison.Ordinal));
            if (existingIdx >= 0)
            {
                table.Indexes[existingIdx] = indexDef.Clone();
            }
            else
            {
                table.Indexes.Add(indexDef.Clone());
            }
        });
    }

    /// <summary>
    /// 删除表的指定物理索引。
    /// </summary>
    /// <param name="tableId">目标表稳定标识。</param>
    /// <param name="indexId">待删除索引稳定标识。</param>
    public void DeleteIndex(string tableId, string indexId)
    {
        ExecuteEdit("删除物理索引", doc =>
        {
            Table? table = doc.FindTable(tableId);
            table?.Indexes.RemoveAll(i => string.Equals(i.Id, indexId, StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// 新增物理外键约束，并自动在同时包含父子表符号的图纸上建立连线符号。
    /// </summary>
    /// <param name="foreignKey">待添加的外键对象。</param>
    public void AddForeignKey(ForeignKey foreignKey)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        ExecuteEdit($"新建外键 {foreignKey.ConstraintName}", doc =>
        {
            ForeignKey copy = foreignKey.Clone();
            doc.ForeignKeys.Add(copy);
            AddForeignKeySymbols(doc, copy);
        });
    }

    /// <summary>
    /// 为同时包含父子表的图纸添加该外键的初始连线。
    /// </summary>
    /// <param name="document">包含目标图纸及表符号的工作副本。</param>
    /// <param name="foreignKey">已加入工作副本的外键。</param>
    private static void AddForeignKeySymbols(ModelDocument document, ForeignKey foreignKey)
    {
        foreach (Diagram diagram in document.Diagrams)
        {
            TableSymbol? source = diagram.TableSymbols.FirstOrDefault(symbol => symbol.TableId == foreignKey.ChildTableId);
            TableSymbol? target = diagram.TableSymbols.FirstOrDefault(symbol => symbol.TableId == foreignKey.ParentTableId);
            if (source is not null && target is not null)
            {
                diagram.ForeignKeySymbols.Add(new ForeignKeySymbol
                {
                    ForeignKeyId = foreignKey.Id,
                    SourceTableSymbolId = source.Id,
                    TargetTableSymbolId = target.Id
                });
            }
        }
    }

    /// <summary>
    /// 更新已有外键约束的属性与列配对配置。
    /// </summary>
    /// <param name="foreignKey">更新后的外键对象。</param>
    public void UpdateForeignKey(ForeignKey foreignKey)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        ExecuteEdit($"编辑外键 {foreignKey.ConstraintName}", doc =>
        {
            int idx = doc.ForeignKeys.FindIndex(f => string.Equals(f.Id, foreignKey.Id, StringComparison.Ordinal));
            if (idx >= 0)
            {
                doc.ForeignKeys[idx] = foreignKey.Clone();
            }
        });
    }

    /// <summary>
    /// 删除指定外键约束及其在全部图纸中的连线符号。
    /// </summary>
    /// <param name="foreignKeyId">待删除外键稳定标识。</param>
    public void DeleteForeignKey(string foreignKeyId, bool deleteSharedNotes = false) =>
        ExecuteEdit("删除外键", doc => RemoveForeignKey(doc, foreignKeyId, deleteSharedNotes));

    /// <summary>按模型标识删除一条概念或逻辑关系及其所有图符，不要求当前图纸存在连线。</summary>
    public void DeleteEntityRelationship(string relationId, bool deleteSharedNotes = false) =>
        ExecuteEdit("删除模型关系", doc =>
        {
            if (doc.ConceptualRelationships.RemoveAll(r => r.Id == relationId) +
                doc.LogicalRelationships.RemoveAll(r => r.Id == relationId) != 1)
                throw new InvalidOperationException("关系不存在或标识不唯一，请重新选择。");
            RemoveRelationSymbols(doc, relationId, deleteSharedNotes);
        });

    private static void RemoveForeignKey(ModelDocument doc, string foreignKeyId, bool deleteSharedNotes)
    {
        doc.ForeignKeys.RemoveAll(f => f.Id == foreignKeyId);
        foreach (var index in doc.Tables.SelectMany(t => t.Indexes).Where(i => i.GeneratedForForeignKeyId == foreignKeyId))
            index.GeneratedForForeignKeyId = null;
        foreach (var diagram in doc.Diagrams)
        {
            var removed = diagram.ForeignKeySymbols.Where(s => s.ForeignKeyId == foreignKeyId).Select(s => s.Id).ToHashSet();
            diagram.ForeignKeySymbols.RemoveAll(s => removed.Contains(s.Id));
            RemoveConnectionNotes(diagram, removed, deleteSharedNotes);
        }
    }

    /// <summary>按图符身份移除本图的一条连线。保留领域对象及其他图纸，所有改动共用一次撤销。</summary>
    public void RemoveConnectionFromDiagram(string diagramId, string symbolId, bool deleteSharedNotes = false)
    {
        ExecuteEdit("仅从本图移除连线", document =>
        {
            var diagram = document.FindDiagram(diagramId) ?? throw new InvalidOperationException("图纸已关闭。");
            if (diagram.ForeignKeySymbols.RemoveAll(s => s.Id == symbolId) + diagram.EdgeSymbols.RemoveAll(s => s.Id == symbolId) == 0)
                throw new InvalidOperationException("连线已不存在。");
            RemoveConnectionNotes(diagram, [symbolId], deleteSharedNotes);
        });
    }

    /// <summary>关系被删除时清理跨图投影。删除单个继承分支时仅匹配该子类。</summary>
    private static void RemoveRelationSymbols(ModelDocument document, string relationId, bool deleteSharedNotes, string? child = null)
    {
        foreach (var sheet in document.Diagrams)
        {
            var removed = sheet.EdgeSymbols.Where(e => e.ModelRelationId == relationId &&
                (child is null || sheet.NodeSymbols.Any(n => n.Id == e.SourceNodeSymbolId && n.ModelObjectId == child)))
                .Select(e => e.Id).ToHashSet();
            RemoveConnectionNotes(sheet, removed, deleteSharedNotes);
            if (child is null)
            {
                removed.UnionWith(sheet.NodeSymbols.Where(n => n.Kind == DiagramSymbolKind.InheritanceHub && n.ModelObjectId == relationId).Select(n => n.Id));
                sheet.NodeSymbols.RemoveAll(n => removed.Contains(n.Id));
            }
            sheet.EdgeSymbols.RemoveAll(e => removed.Contains(e.Id));
            sheet.NoteLinks.RemoveAll(l => removed.Contains(l.SourceId) || removed.Contains(l.TargetId));
        }
    }

    /// <summary>
    /// 新建一张指定模型记法类别的可视化建模图纸（支持 PDM、LDM、CDM、BPM 业务流程图、OOM UML 类图与项目依赖图）。
    /// </summary>
    /// <param name="name">图纸名称。</param>
    /// <param name="description">图纸描述。</param>
    /// <param name="kind">图纸记法类别（默认物理 ER 图）。</param>
    /// <returns>新建图纸的稳定标识。</returns>
    public string AddDiagram(string name, string description = "", DiagramKind kind = DiagramKind.PhysicalEr)
        => AddDiagram(name, description, kind, null);

    /// <summary>创建图纸并保留其原生 BPM 子类型，撤销时整体移除。</summary>
    public string AddDiagram(string name, string description, DiagramKind kind, string? bpmDiagramType)
    {
        string diagramId = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新建{kind}图纸 {name}", doc =>
        {
            doc.Diagrams.Add(new Diagram
            {
                Id = diagramId,
                Name = name,
                Kind = kind,
                BpmDiagramType = bpmDiagramType,
                Description = description
            });
        });

        return diagramId;
    }

    /// <summary>
    /// 重命名指定图纸。
    /// </summary>
    /// <param name="diagramId">目标图纸稳定标识。</param>
    /// <param name="newName">新名称。</param>
    public void RenameDiagram(string diagramId, string newName)
    {
        ExecuteEdit($"重命名图纸 {newName}", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is not null)
            {
                diagram.Name = newName;
            }
        });
    }

    /// <summary>保存活动图纸的页面设置，确保打开编辑器后同一设置未被其他操作替换。</summary>
    /// <param name="diagramId">正在编辑的图纸标识。</param>
    /// <param name="expected">打开页面设置时的已保存值。</param>
    /// <param name="setup">完成验证的纸张尺寸、方向和页边距。</param>
    /// <returns>图纸匹配且可保存或设置未变化时返回 <c>true</c>。</returns>
    public bool TrySetDiagramPageSetup(string diagramId, DiagramPageSetup? expected, DiagramPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        Diagram? diagram = Document.FindDiagram(diagramId);
        if (diagram is null || diagram.PageSetup != expected || !setup.HasPrintableArea())
        {
            return false;
        }

        if (diagram.PageSetup != setup)
        {
            ExecuteEdit($"设置图纸页面 {diagram.Name}", document => document.FindDiagram(diagramId)!.PageSetup = setup);
        }

        return true;
    }

    /// <summary>
    /// 删除指定图纸的视图布局，保留领域对象。不存在的图纸及最后一张图纸均不产生撤销记录。
    /// 删除默认图纸时，同一次撤销可一并恢复图纸和默认引用。
    /// </summary>
    /// <param name="diagramId">待删除图纸稳定标识。</param>
    public void DeleteDiagram(string diagramId)
    {
        int index = Document.Diagrams.FindIndex(d => d.Id == diagramId);
        if (Document.Diagrams.Count <= 1 || index < 0)
        {
            return;
        }

        ExecuteEdit("删除图纸", doc =>
        {
            var removed = doc.Diagrams[index];
            doc.Diagrams.RemoveAt(index);
            if (doc.DefaultDiagramId == diagramId)
            {
                // 混合模型优先保留同类图纸，使原生格式导出时仍能解析默认引用。
                doc.DefaultDiagramId = (doc.Diagrams.FirstOrDefault(d => d.Kind == removed.Kind) ?? doc.Diagrams[0]).Id;
            }
        });
    }

    /// <summary>
    /// 将已有表放置到目标图纸上（允许同一张表在多张图纸以及同一图纸中出现多个独立符号），并自动补全该图纸上的外键连线。
    /// </summary>
    /// <param name="diagramId">目标图纸稳定标识。</param>
    /// <param name="tableId">待放置表的稳定标识。</param>
    /// <param name="x">符号左上角 X 坐标。</param>
    /// <param name="y">符号左上角 Y 坐标。</param>
    /// <returns>新创建的表图形符号稳定标识。</returns>
    public string PlaceTableOnDiagram(string diagramId, string tableId, double x, double y)
    {
        string symbolId = Guid.NewGuid().ToString("N");
        ExecuteEdit("在图纸放置表符号", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            Table? table = doc.FindTable(tableId);
            if (diagram is null || table is null)
            {
                return;
            }

            TableSymbol newSymbol = new()
            {
                Id = symbolId,
                TableId = tableId,
                X = x,
                Y = y,
                Width = 248,
                Height = Math.Max(124, 56 + table.Columns.Count * 24),
                AccentColor = "#1677FF"
            };
            diagram.TableSymbols.Add(newSymbol);

            // 自动连接图纸中已有的相关表符号
            foreach (ForeignKey fk in doc.ForeignKeys)
            {
                if (string.Equals(fk.ChildTableId, tableId, StringComparison.Ordinal))
                {
                    TableSymbol? parentSym = diagram.TableSymbols.FirstOrDefault(s => string.Equals(s.TableId, fk.ParentTableId, StringComparison.Ordinal));
                    if (parentSym is not null)
                    {
                        diagram.ForeignKeySymbols.Add(new ForeignKeySymbol
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            ForeignKeyId = fk.Id,
                            SourceTableSymbolId = newSymbol.Id,
                            TargetTableSymbolId = parentSym.Id,
                            ShowLabel = true
                        });
                    }
                }
                else if (string.Equals(fk.ParentTableId, tableId, StringComparison.Ordinal))
                {
                    TableSymbol? childSym = diagram.TableSymbols.FirstOrDefault(s => string.Equals(s.TableId, fk.ChildTableId, StringComparison.Ordinal));
                    if (childSym is not null)
                    {
                        diagram.ForeignKeySymbols.Add(new ForeignKeySymbol
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            ForeignKeyId = fk.Id,
                            SourceTableSymbolId = childSym.Id,
                            TargetTableSymbolId = newSymbol.Id,
                            ShowLabel = true
                        });
                    }
                }
            }
        });

        return symbolId;
    }

    /// <summary>
    /// 仅从指定图纸移除单个表图形符号或通用模型节点符号（绝不删除底层领域对象，也不影响其他图纸中的符号）。
    /// </summary>
    /// <param name="diagramId">图纸稳定标识。</param>
    /// <param name="symbolId">待移除的图形符号稳定标识。</param>
    public void RemoveSymbolFromDiagram(string diagramId, string symbolId, bool deleteSharedNotes = false)
    {
        ExecuteEdit("从图纸移除图形符号", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is null)
            {
                return;
            }

            RemoveConnectionNotes(diagram, AttachedConnections(diagram, symbolId), deleteSharedNotes);
            diagram.NoteLinks.RemoveAll(l => l.SourceId == symbolId || l.TargetId == symbolId);
            diagram.TableSymbols.RemoveAll(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
            diagram.ForeignKeySymbols.RemoveAll(s =>
                string.Equals(s.SourceTableSymbolId, symbolId, StringComparison.Ordinal)
                || string.Equals(s.TargetTableSymbolId, symbolId, StringComparison.Ordinal));
            diagram.NodeSymbols.RemoveAll(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
            diagram.EdgeSymbols.RemoveAll(s =>
                string.Equals(s.SourceNodeSymbolId, symbolId, StringComparison.Ordinal)
                || string.Equals(s.TargetNodeSymbolId, symbolId, StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// 提交表符号或任意通用模型节点符号拖拽后的最终坐标，单次拖动仅形成一条撤销命令，且不改变底层 DDL 输出。
    /// </summary>
    /// <param name="diagramId">图纸稳定标识。</param>
    /// <param name="symbolId">被移动的表符号或通用节点符号稳定标识。</param>
    /// <param name="newX">目标水平坐标。</param>
    /// <param name="newY">目标垂直坐标。</param>
    public void MoveTableSymbol(string diagramId, string symbolId, double newX, double newY)
    {
        Diagram? currentDiagram = Document.FindDiagram(diagramId);
        if (currentDiagram is null)
        {
            return;
        }

        TableSymbol? currentSymbol = currentDiagram.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
        if (currentSymbol is not null)
        {
            if (Math.Abs(currentSymbol.X - newX) < 0.5 && Math.Abs(currentSymbol.Y - newY) < 0.5)
            {
                return;
            }

            ExecuteEdit("移动表图形符号", doc =>
            {
                Diagram? diagram = doc.FindDiagram(diagramId);
                TableSymbol? symbol = diagram?.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
                if (diagram is not null && symbol is not null)
                {
                    double rx = Math.Round(newX, 1);
                    double ry = Math.Round(newY, 1);
                    double dx = rx - symbol.X;
                    double dy = ry - symbol.Y;
                    symbol.X = rx;
                    symbol.Y = ry;
                    TranslateConnectedAnchors(diagram, symbol.Id, dx, dy);
                }
            });
            return;
        }

        DiagramNodeSymbol? genericNode = currentDiagram.NodeSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
        if (genericNode is not null
            && (Math.Abs(genericNode.X - newX) >= 0.5 || Math.Abs(genericNode.Y - newY) >= 0.5))
        {
            ExecuteEdit("移动图形符号", doc =>
            {
                Diagram diagram = doc.FindDiagram(diagramId)!;
                DiagramNodeSymbol? node = diagram.NodeSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
                if (node is not null)
                {
                    double rx = Math.Round(newX, 1);
                    double ry = Math.Round(newY, 1);
                    double dx = rx - node.X;
                    double dy = ry - node.Y;
                    node.X = rx;
                    node.Y = ry;
                    TranslateConnectedAnchors(diagram, node.Id, dx, dy);
                    PositionAttachedEvents(diagram);
                }
            });
        }
    }

    /// <summary>
    /// 对指定图纸的全部表符号与通用模型符号执行整齐网格自动布局并重置手工连线转折点。
    /// </summary>
    /// <param name="diagramId">目标图纸稳定标识。</param>
    public void AutoLayoutDiagram(string diagramId)
    {
        ExecuteEdit("自动布局图纸", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is null || diagram.TotalNodeCount == 0)
            {
                return;
            }

            int totalCount = diagram.TotalNodeCount;
            int columnsPerRow = Math.Max(2, (int)Math.Ceiling(Math.Sqrt(totalCount)));
            double currentX = 56;
            double currentY = 56;
            double rowMaxHeight = 0;
            int idx = 0;

            foreach (TableSymbol sym in diagram.TableSymbols)
            {
                Table? table = doc.FindTable(sym.TableId);
                sym.Width = 256;
                sym.Height = Math.Max(128, 56 + (table?.Columns.Count ?? 1) * 24);
                sym.X = currentX;
                sym.Y = currentY;
                rowMaxHeight = Math.Max(rowMaxHeight, sym.Height);
                idx++;
                if (idx % columnsPerRow == 0)
                {
                    currentX = 56;
                    currentY += rowMaxHeight + 76;
                    rowMaxHeight = 0;
                }
                else
                {
                    currentX += sym.Width + 88;
                }
            }

            foreach (DiagramNodeSymbol node in diagram.NodeSymbols)
            {
                node.X = currentX;
                node.Y = currentY;
                rowMaxHeight = Math.Max(rowMaxHeight, node.Height);
                idx++;
                if (idx % columnsPerRow == 0)
                {
                    currentX = 56;
                    currentY += rowMaxHeight + 76;
                    rowMaxHeight = 0;
                }
                else
                {
                    currentX += node.Width + 88;
                }
            }

            foreach (ForeignKeySymbol fkSym in diagram.ForeignKeySymbols)
            {
                fkSym.BendPoints.Clear();
                fkSym.SourceAnchor = null;
                fkSym.TargetAnchor = null;
            }

            foreach (DiagramEdgeSymbol edgeSym in diagram.EdgeSymbols)
            {
                edgeSym.BendPoints.Clear();
                edgeSym.SourceAnchor = null;
                edgeSym.TargetAnchor = null;
            }
            PositionAttachedEvents(diagram);
        });
    }

    /// <summary>移动图元时同步平移与之相连的精确边端点锚点，避免连线端点滞留在原位悬空。</summary>
    /// <param name="diagram">所属图纸。</param>
    /// <param name="symbolId">被移动图元的稳定标识。</param>
    /// <param name="dx">水平位移量。</param>
    /// <param name="dy">垂直位移量。</param>
    private static void TranslateConnectedAnchors(Diagram diagram, string symbolId, double dx, double dy)
    {
        if (Math.Abs(dx) < 0.01 && Math.Abs(dy) < 0.01) return;
        TransformConnectedAnchors(diagram, symbolId, p => new DiagramPoint(p.X + dx, p.Y + dy));
    }

    /// <summary>只变更被移动或缩放的图符一端，保留另一端及用户放置的折点。自引用的两端分别处理。</summary>
    private static void TransformConnectedAnchors(Diagram diagram, string symbolId, Func<DiagramPoint, DiagramPoint> transform)
    {
        foreach (var edge in diagram.ForeignKeySymbols)
        {
            if (edge.SourceTableSymbolId == symbolId && edge.SourceAnchor is { } start) edge.SourceAnchor = transform(start);
            if (edge.TargetTableSymbolId == symbolId && edge.TargetAnchor is { } end) edge.TargetAnchor = transform(end);
        }
        foreach (var edge in diagram.EdgeSymbols)
        {
            if (edge.SourceNodeSymbolId == symbolId && edge.SourceAnchor is { } start) edge.SourceAnchor = transform(start);
            if (edge.TargetNodeSymbolId == symbolId && edge.TargetAnchor is { } end) edge.TargetAnchor = transform(end);
        }
    }

    /// <summary>
    /// 更新文档名称、目标数据库方言与版本号配置。
    /// </summary>
    /// <param name="displayName">文档显示名。</param>
    /// <param name="dialect">目标数据库方言。</param>
    /// <param name="dialectVersion">目标方言版本字符串。</param>
    public void UpdateDocumentSettings(string displayName, DatabaseDialectKind dialect, string dialectVersion)
    {
        ExecuteEdit($"切换模型设置 ({dialect})", doc =>
        {
            doc.DisplayName = displayName;
            PhysicalDatabaseTarget.Change(doc, dialect, dialectVersion);
        });
    }

    /// <summary>
    /// 将差异预览中用户勾选的变更条目一次性合并到当前文档，整体形成单条可撤销命令。
    /// </summary>
    /// <param name="selectedItems">用户勾选确认的差异条目列表。</param>
    /// <param name="sourceTitle">来源名称描述。</param>
    /// <exception cref="InvalidOperationException">勾选组合或来源数据引入失效的外键引用。</exception>
    public void ApplyDiffItems(IReadOnlyList<ModelDiffItem> selectedItems, string sourceTitle)
    {
        ArgumentNullException.ThrowIfNull(selectedItems);
        List<ModelDiffItem> effectiveItems = selectedItems.Where(item => item.IsSelected).ToList();
        if (effectiveItems.Count == 0)
        {
            return;
        }

        ModelValidator validator = new();
        HashSet<(string Code, string? ObjectId, string Message)> existingErrors = validator.Validate(Document)
            .Where(IsForeignKeyMergeError)
            .Select(error => (error.Code, error.TargetObjectId, error.Message))
            .ToHashSet();
        ExecuteEdit($"应用来自“{sourceTitle}”的 {effectiveItems.Count} 项变更", doc =>
        {
            Diagram activeDiagram = doc.Diagrams[0];
            int newlyPlacedCount = 0;
            double rowY = activeDiagram.TableSymbols.Count == 0 ? 80
                : activeDiagram.TableSymbols.Max(symbol => symbol.Y + symbol.Height) + 48;
            double rowHeight = 0;

            // 先处理表变更，再处理外键变更，确保外键能绑定到最新表结构
            foreach (ModelDiffItem item in effectiveItems.Where(i => string.Equals(i.ObjectKind, "Table", StringComparison.Ordinal)))
            {
                switch (item.ChangeKind)
                {
                    case DiffChangeKind.Added when item.IncomingTable is not null:
                        Table addedTable = item.IncomingTable.Clone();
                        if (!string.IsNullOrWhiteSpace(addedTable.Schema)
                            && !doc.Schemas.Contains(addedTable.Schema, StringComparer.OrdinalIgnoreCase))
                        {
                            doc.Schemas.Add(addedTable.Schema);
                        }

                        doc.Tables.Add(addedTable);
                        if (item.UseSourceDiagrams) break;
                        double height = Math.Max(128, 56 + addedTable.Columns.Count * 24);
                        activeDiagram.TableSymbols.Add(new TableSymbol
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            TableId = addedTable.Id,
                            X = 80 + (newlyPlacedCount % 3) * 300,
                            Y = rowY,
                            Width = 248,
                            Height = height,
                            AccentColor = "#52C41A"
                        });
                        newlyPlacedCount++;
                        rowHeight = Math.Max(rowHeight, height);
                        if (newlyPlacedCount % 3 == 0)
                        {
                            rowY += rowHeight + 48;
                            rowHeight = 0;
                        }
                        break;

                    case DiffChangeKind.Modified when item.IncomingTable is not null && item.ExistingObjectId is not null:
                    case DiffChangeKind.PendingConfirmation when item.IncomingTable is not null && item.ExistingObjectId is not null:
                        Table? existingTable = doc.FindTable(item.ExistingObjectId);
                        if (existingTable is not null)
                        {
                            // 保留原表的稳定 ID，保证现有图纸符号和未删除引用不失效
                            string preservedId = existingTable.Id;
                            Table merged = item.IncomingTable.Clone();
                            merged.Id = preservedId;

                            int existingIndex = doc.Tables.FindIndex(t => string.Equals(t.Id, preservedId, StringComparison.Ordinal));
                            if (existingIndex >= 0)
                            {
                                doc.Tables[existingIndex] = merged;
                                ResizeSymbolsForTable(doc, merged);
                            }
                        }
                        break;

                    case DiffChangeKind.Removed when item.ExistingObjectId is not null:
                        string removeId = item.ExistingObjectId;
                        doc.Tables.RemoveAll(t => string.Equals(t.Id, removeId, StringComparison.Ordinal));
                        doc.ForeignKeys.RemoveAll(fk =>
                            string.Equals(fk.ParentTableId, removeId, StringComparison.Ordinal)
                            || string.Equals(fk.ChildTableId, removeId, StringComparison.Ordinal));
                        foreach (Diagram diagram in doc.Diagrams)
                        {
                            HashSet<string> symIds = diagram.TableSymbols
                                .Where(s => string.Equals(s.TableId, removeId, StringComparison.Ordinal))
                                .Select(s => s.Id)
                                .ToHashSet(StringComparer.Ordinal);
                            diagram.TableSymbols.RemoveAll(s => symIds.Contains(s.Id));
                            diagram.ForeignKeySymbols.RemoveAll(s =>
                                symIds.Contains(s.SourceTableSymbolId) || symIds.Contains(s.TargetTableSymbolId));
                        }
                        break;
                }
            }

            foreach (ModelDiffItem item in effectiveItems.Where(i => string.Equals(i.ObjectKind, "ForeignKey", StringComparison.Ordinal)))
            {
                switch (item.ChangeKind)
                {
                    case DiffChangeKind.Added when item.IncomingForeignKey is not null:
                        ForeignKey added = item.IncomingForeignKey.Clone();
                        doc.ForeignKeys.Add(added);
                        AddForeignKeySymbols(doc, added);
                        break;

                    case DiffChangeKind.Modified when item.IncomingForeignKey is not null && item.ExistingObjectId is not null:
                        int fkIdx = doc.ForeignKeys.FindIndex(f => string.Equals(f.Id, item.ExistingObjectId, StringComparison.Ordinal));
                        if (fkIdx >= 0)
                        {
                            ForeignKey updated = item.IncomingForeignKey.Clone();
                            updated.Id = item.ExistingObjectId;
                            doc.ForeignKeys[fkIdx] = updated;
                        }
                        break;

                    case DiffChangeKind.Removed when item.ExistingObjectId is not null:
                        doc.ForeignKeys.RemoveAll(f => string.Equals(f.Id, item.ExistingObjectId, StringComparison.Ordinal));
                        foreach (Diagram diagram in doc.Diagrams)
                        {
                            diagram.ForeignKeySymbols.RemoveAll(s => string.Equals(s.ForeignKeyId, item.ExistingObjectId, StringComparison.Ordinal));
                        }
                        break;
                }
            }

            foreach (var change in effectiveItems) change.ApplyObject?.Invoke(doc);
            // 仅拒绝合并新引入的引用错误，允许在已有问题的文档上逐步应用可修复项。
            ModelDiagnostic? introducedError = validator.Validate(doc).FirstOrDefault(error =>
                IsForeignKeyMergeError(error) && !existingErrors.Contains((error.Code, error.TargetObjectId, error.Message)));
            if (introducedError is not null)
            {
                throw new InvalidOperationException($"无法合并所选变更。{introducedError.Message} 请检查相关的表、键和外键是否一并勾选。");
            }
        });
    }

    /// <summary>
    /// 判断诊断是否属于可由部分勾选的表、键或外键变更引入的引用完整性错误。
    /// </summary>
    /// <param name="diagnostic">变更前后校验产生的诊断。</param>
    /// <returns>错误会造成外键悬空或引用规则无效时返回 <c>true</c>。</returns>
    private static bool IsForeignKeyMergeError(ModelDiagnostic diagnostic)
    {
        return diagnostic.Severity == DiagnosticSeverity.Error
            && diagnostic.Code is "MDL022" or "MDL023" or "MDL024" or "MDL025" or "MDL026" or "MDL027" or "MDL029" or "MDL030" or "MDL037";
    }

    /// <summary>
    /// 执行逻辑模型向物理模型的正向转换，并将全部转换结果记录为一条可撤销命令。
    /// </summary>
    /// <param name="transformer">逻辑到物理转换服务。</param>
    public void TransformLogicalToPhysical(ILogicalToPhysicalTransformer transformer, string? diagramId = null)
    {
        ArgumentNullException.ThrowIfNull(transformer);
        var input = Document.Clone();
        input.DefaultDiagramId = diagramId ?? input.DefaultDiagramId;
        ModelDocument transformed = transformer.Transform(input);
        SnapshotModelCommand command = new("逻辑模型正向转换为物理模型", Document, transformed);
        CommitCommand(command);
    }

    /// <summary>
    /// 新增一个逻辑实体（默认附带业务主标识属性）并自动摆放至 LDM 逻辑 ER 图纸。
    /// </summary>
    /// <param name="displayName">实体显示名。</param>
    /// <param name="code">实体编码。</param>
    /// <returns>新建逻辑实体的稳定标识。</returns>
    public string AddLogicalEntity(string displayName, string code)
        => AddLogicalEntity(displayName, code, null, null, null);

    /// <summary>在目标逻辑图纸的指定位置创建实体，整个操作可以一次撤销。</summary>
    public string AddLogicalEntity(string displayName, string code, string? diagramId, double? x, double? y)
    {
        string entityId = Guid.NewGuid().ToString("N");
        string attrId = Guid.NewGuid().ToString("N");

        ExecuteEdit($"新建逻辑实体 {displayName}", doc =>
        {
            doc.LogicalEntities.Add(new LogicalEntity
            {
                Id = entityId,
                DisplayName = displayName,
                Code = code,
                Attributes =
                [
                    new LogicalAttribute
                    {
                        Id = attrId,
                        DisplayName = "唯一编码",
                        Code = "Id",
                        LogicalType = LogicalDataType.BigInteger,
                        IsMandatory = true
                    }
                ],
                Identifiers =
                [
                    new LogicalIdentifier
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = $"PK_{code}",
                        IsPrimary = true,
                        AttributeIds = [attrId]
                    }
                ]
            });

            Diagram? ldmDiagram = ResolveTypedDiagram(doc, diagramId, DiagramKind.LogicalEr, "LDM · 逻辑数据模型图");
            int count = ldmDiagram?.NodeSymbols.Count ?? 0;
            ldmDiagram?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = entityId,
                Kind = DiagramSymbolKind.LogicalEntity,
                X = x ?? 64 + (count % 3) * 300,
                Y = y ?? 64 + (count / 3) * 220,
                Width = 248,
                Height = 132,
                AccentColor = "#722ED1"
            });
        });

        return entityId;
    }

    /// <summary>
    /// 向指定逻辑实体添加一个业务属性。
    /// </summary>
    /// <param name="entityId">逻辑实体稳定标识。</param>
    /// <param name="attribute">待添加的逻辑属性。</param>
    public void AddLogicalAttribute(string entityId, LogicalAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        ExecuteEdit($"添加逻辑属性 {attribute.DisplayName}", doc =>
        {
            LogicalEntity? entity = doc.LogicalEntities.FirstOrDefault(e => string.Equals(e.Id, entityId, StringComparison.Ordinal));
            entity?.Attributes.Add(attribute.Clone());
        });
    }

    /// <summary>
    /// 添加逻辑实体之间的逻辑关系。
    /// </summary>
    /// <param name="relationship">逻辑关系定义。</param>
    public void AddLogicalRelationship(LogicalRelationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ExecuteEdit($"添加逻辑关系 {relationship.DisplayName}", doc =>
        {
            doc.LogicalRelationships.Add(relationship.Clone());
        });
    }

    /// <summary>
    /// 提交命令、清空重做堆栈、更新脏标记并通知监听者。
    /// </summary>
    /// <param name="command">已准备好的编辑命令。</param>
    private void CommitCommand(IModelCommand command)
    {
        Document = command.Execute(Document);
        _undoStack.Push(command);
        _redoStack.Clear();
        OnDocumentChanged();
    }

    /// <summary>
    /// 当表列数变化时自适应调整全部图纸中指向该表的符号高度。
    /// </summary>
    /// <param name="document">目标文档。</param>
    /// <param name="table">发生列数变化的表。</param>
    private static void ResizeSymbolsForTable(ModelDocument document, Table table)
    {
        double expectedHeight = Math.Max(124, 56 + table.Columns.Count * 24);
        foreach (Diagram diagram in document.Diagrams)
        {
            foreach (TableSymbol sym in diagram.TableSymbols.Where(s => string.Equals(s.TableId, table.Id, StringComparison.Ordinal)))
            {
                var oldBounds = (sym.X, sym.Y, sym.Width, sym.Height);
                TransformConnectedAnchors(diagram, sym.Id, p => ManualRelationshipPath.Reframe(p, oldBounds, (sym.X, sym.Y, sym.Width, expectedHeight)));
                sym.Height = expectedHeight;
            }
        }
    }

    /// <summary>
    /// 确保文档至少拥有一张默认图纸，避免画布初始化出现空集合异常。
    /// </summary>
    /// <param name="document">待检查的文档。</param>
    private static void EnsureAtLeastOneDiagram(ModelDocument document)
    {
        if (document.Diagrams.Count == 0)
        {
            document.Diagrams.Add(new Diagram
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "主物理图纸",
                Description = "默认物理数据模型 ER 图纸"
            });
        }
    }

    /// <summary>
    /// 执行概念模型向逻辑模型的正向转换（展开 DataItem 并自动拆解 M:N 多对多关系）。
    /// </summary>
    /// <param name="transformer">CDM 到 LDM 转换服务。</param>
    public void TransformConceptualToLogical(IConceptualToLogicalTransformer transformer)
    {
        ArgumentNullException.ThrowIfNull(transformer);
        ModelDocument transformed = transformer.Transform(Document);
        SnapshotModelCommand command = new("概念模型 (CDM) 正向转换为逻辑模型 (LDM)", Document, transformed);
        CommitCommand(command);
    }

    /// <summary>
    /// 执行物理模型向面向对象 UML 模型的正向转换（生成领域类与 UML 类图）。
    /// </summary>
    /// <param name="transformer">PDM 到 OOM 转换服务。</param>
    public void TransformPhysicalToOom(IPhysicalToOomTransformer transformer)
    {
        ArgumentNullException.ThrowIfNull(transformer);
        ModelDocument transformed = transformer.Transform(Document);
        SnapshotModelCommand command = new("物理模型 (PDM) 正向转换为面向对象模型 (OOM)", Document, transformed);
        CommitCommand(command);
    }

    /// <summary>
    /// 新增一条概念数据模型共享数据项（DataItem）。
    /// </summary>
    /// <param name="displayName">显示名。</param>
    /// <param name="code">数据项编码。</param>
    /// <param name="dataType">逻辑数据类型。</param>
    /// <param name="length">可选长度。</param>
    /// <returns>新建数据项的稳定标识。</returns>
    public string AddDataItem(string displayName, string code, LogicalDataType dataType, int? length = null)
    {
        string id = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新建概念数据项 {displayName}", doc =>
        {
            doc.DataItems.Add(new DataItem
            {
                Id = id,
                DisplayName = displayName,
                Code = code,
                LogicalType = dataType,
                Length = length
            });
        });

        return id;
    }

    /// <summary>
    /// 新增概念实体（默认附带主标识数据项）并在指定概念图纸中摆放图形符号。
    /// </summary>
    /// <param name="displayName">实体显示名。</param>
    /// <param name="code">实体编码。</param>
    /// <param name="diagramId">目标概念图纸标识。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>新建概念实体稳定标识。</returns>
    public string AddConceptualEntity(string displayName, string code, string? diagramId, double x, double y)
    {
        string entityId = Guid.NewGuid().ToString("N");
        string dataItemId = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新建概念实体 {displayName}", doc =>
        {
            doc.DataItems.Add(new DataItem
            {
                Id = dataItemId,
                DisplayName = $"{displayName}编号",
                Code = $"{code}Id",
                LogicalType = LogicalDataType.BigInteger
            });

            doc.ConceptualEntities.Add(new ConceptualEntity
            {
                Id = entityId,
                DisplayName = displayName,
                Code = code,
                Attributes =
                [
                    new ConceptualAttribute
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        DataItemId = dataItemId,
                        IsMandatory = true,
                        IsPrimaryIdentifier = true
                    }
                ]
            });

            Diagram? diagram = ResolveTypedDiagram(doc, diagramId, DiagramKind.ConceptualEr, "CDM · 概念数据模型图");
            diagram?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = entityId,
                Kind = DiagramSymbolKind.ConceptualEntity,
                X = x,
                Y = y,
                Width = 240,
                Height = 128,
                AccentColor = "#08979C"
            });
        });

        return entityId;
    }

    /// <summary>
    /// 更新概念实体的显示名、编码与注释。
    /// </summary>
    /// <param name="entityId">概念实体标识。</param>
    /// <param name="displayName">新显示名。</param>
    /// <param name="code">新编码。</param>
    /// <param name="comment">新注释。</param>
    public void UpdateConceptualEntity(string entityId, string displayName, string code, string comment)
    {
        ExecuteEdit($"编辑概念实体 {displayName}", doc =>
        {
            ConceptualEntity? entity = doc.FindConceptualEntity(entityId);
            if (entity is null)
            {
                return;
            }

            entity.DisplayName = displayName;
            entity.Code = code;
            entity.Comment = comment;
        });
    }

    /// <summary>
    /// 将已有或新建概念数据项绑定到指定概念实体作为属性。
    /// </summary>
    /// <param name="entityId">概念实体稳定标识。</param>
    /// <param name="dataItemId">共享数据项稳定标识。</param>
    /// <param name="isMandatory">是否必填。</param>
    /// <param name="isPrimaryId">是否主标识。</param>
    public void AttachDataItemToConceptualEntity(string entityId, string dataItemId, bool isMandatory, bool isPrimaryId)
    {
        ExecuteEdit("为概念实体绑定数据项", doc =>
        {
            ConceptualEntity? entity = doc.FindConceptualEntity(entityId);
            if (entity is null || doc.FindDataItem(dataItemId) is null)
            {
                return;
            }

            entity.Attributes.Add(new ConceptualAttribute
            {
                Id = Guid.NewGuid().ToString("N"),
                DataItemId = dataItemId,
                IsMandatory = isMandatory || isPrimaryId,
                IsPrimaryIdentifier = isPrimaryId
            });
        });
    }

    /// <summary>
    /// 在两个概念实体间建立关系（原生支持 1:1、1:N 及 M:N 多对多）并在概念图纸自动连线。
    /// </summary>
    /// <param name="relationship">概念关系定义。</param>
    public void AddConceptualRelationship(ConceptualRelationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ExecuteEdit($"新建概念关系 {relationship.DisplayName}", doc =>
        {
            ConceptualRelationship copy = relationship.Clone();
            doc.ConceptualRelationships.Add(copy);

            foreach (Diagram diag in doc.Diagrams.Where(d => d.Kind == DiagramKind.ConceptualEr))
            {
                DiagramNodeSymbol? s1 = diag.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, copy.EntityOneId, StringComparison.Ordinal));
                DiagramNodeSymbol? s2 = diag.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, copy.EntityTwoId, StringComparison.Ordinal));
                if (s1 is not null && s2 is not null)
                {
                    diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelRelationId = copy.Id,
                        SourceNodeSymbolId = s1.Id,
                        TargetNodeSymbolId = s2.Id,
                        StyleKind = copy.IsManyToMany ? "CdmManyToMany" : "CdmRelation",
                        Label = copy.DisplayName,
                        SourceCardinality = FormatCardinalityShort(copy.TwoToOneCardinality),
                        TargetCardinality = FormatCardinalityShort(copy.OneToTwoCardinality)
                    });
                }
            }
        });
    }

    /// <summary>
    /// 删除概念实体及其关联关系和图纸符号。
    /// </summary>
    /// <param name="entityId">待删除概念实体标识。</param>
    public void DeleteConceptualEntity(string entityId)
    {
        ExecuteEdit("删除概念实体", doc =>
        {
            doc.ConceptualEntities.RemoveAll(e => string.Equals(e.Id, entityId, StringComparison.Ordinal));
            doc.ConceptualRelationships.RemoveAll(r =>
                string.Equals(r.EntityOneId, entityId, StringComparison.Ordinal)
                || string.Equals(r.EntityTwoId, entityId, StringComparison.Ordinal));

            // 同步清理引用该实体的概念继承（父实体删除则整条继承移除；子实体删除则移出子列表，空继承一并移除）
            List<string> removedInhIds = [];
            foreach (ConceptualInheritance inh in doc.ConceptualInheritances)
            {
                if (string.Equals(inh.ParentEntityId, entityId, StringComparison.Ordinal))
                {
                    removedInhIds.Add(inh.Id);
                }
                else
                {
                    inh.ChildEntityIds.RemoveAll(cid => string.Equals(cid, entityId, StringComparison.Ordinal));
                    if (inh.ChildEntityIds.Count == 0)
                    {
                        removedInhIds.Add(inh.Id);
                    }
                }
            }

            if (removedInhIds.Count > 0)
            {
                doc.ConceptualInheritances.RemoveAll(i => removedInhIds.Contains(i.Id));
                foreach (string inhId in removedInhIds)
                {
                    RemoveNodeSymbolsForModelObject(doc, inhId);
                    foreach (Diagram d in doc.Diagrams)
                    {
                        d.EdgeSymbols.RemoveAll(e => string.Equals(e.ModelRelationId, inhId, StringComparison.Ordinal));
                    }
                }
            }

            RemoveNodeSymbolsForModelObject(doc, entityId);
        });
    }

    /// <summary>
    /// 新增物理数据库视图（PDM View）并放置视图卡片到当前物理图纸。
    /// </summary>
    /// <param name="view">数据库视图对象。</param>
    /// <param name="diagramId">目标物理图纸标识。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>视图稳定标识。</returns>
    public string AddDatabaseView(DatabaseView view, string? diagramId, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(view);
        ExecuteEdit($"新建物理视图 {view.Code}", doc =>
        {
            DatabaseView copy = view.Clone();
            doc.Views.Add(copy);
            Diagram? diagram = ResolveTypedDiagram(doc, diagramId, DiagramKind.PhysicalEr, "主物理图纸");
            diagram?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = copy.Id,
                Kind = DiagramSymbolKind.DatabaseView,
                X = x,
                Y = y,
                Width = 252,
                Height = 112,
                AccentColor = "#13C2C2"
            });
        });

        return view.Id;
    }

    /// <summary>
    /// 新增物理表触发器（PDM Trigger）。
    /// </summary>
    /// <param name="trigger">触发器对象。</param>
    public void AddDatabaseTrigger(DatabaseTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ExecuteEdit($"新建触发器 {trigger.Name}", doc => doc.Triggers.Add(trigger.Clone()));
    }

    /// <summary>
    /// 新增物理存储过程（PDM StoredProcedure）。
    /// </summary>
    /// <param name="procedure">存储过程对象。</param>
    public void AddStoredProcedure(StoredProcedure procedure)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        ExecuteEdit($"新建存储过程 {procedure.Name}", doc => doc.StoredProcedures.Add(procedure.Clone()));
    }

    /// <summary>
    /// 新增业务流程泳道（BPM Swimlane / 组织单元）。
    /// </summary>
    /// <param name="name">角色或部门名称。</param>
    /// <param name="accentColor">泳道强调色。</param>
    /// <returns>新建泳道稳定标识。</returns>
    public string AddBpmLane(string name, string accentColor = "#1677FF")
    {
        string laneId = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新建流程泳道 {name}", doc =>
        {
            double nextY = doc.BpmLanes.Count == 0
                ? 32
                : doc.BpmLanes.Max(l => l.Y + l.Height) + 14;
            doc.BpmLanes.Add(new BpmLane
            {
                Id = laneId,
                Name = name,
                Code = $"LANE_{doc.BpmLanes.Count + 1}",
                X = 32,
                Y = nextY,
                Width = 1040,
                Height = 168,
                AccentColor = accentColor
            });
        });

        return laneId;
    }

    /// <summary>
    /// 新增业务流程节点（开始、结束、流程活动、子流程、决策网关、并行同步或资源存储）并自动摆放至 BPM 流程图画布。
    /// </summary>
    /// <param name="name">节点名称。</param>
    /// <param name="kind">节点 BPM 图元种类。</param>
    /// <param name="laneId">可选归属泳道标识。</param>
    /// <param name="diagramId">目标 BPM 图纸标识。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>新建流程节点稳定标识。</returns>
    public string AddBpmNode(string name, BpmNodeKind kind, string? laneId, string? diagramId, double x, double y)
    {
        string nodeId = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新建流程节点 {name}", doc =>
        {
            Diagram? diag = ResolveTypedDiagram(doc, diagramId, DiagramKind.BusinessProcess, "BPM · 业务流程图");
            doc.BpmNodes.Add(new BpmNode
            {
                Id = nodeId,
                Name = name,
                Code = $"BPM_{doc.BpmNodes.Count + 1}",
                Kind = kind,
                OwnerId = diag?.BpmOwnerId,
                LaneId = laneId,
                Performer = doc.BpmLanes.FirstOrDefault(l => string.Equals(l.Id, laneId, StringComparison.Ordinal))?.Name ?? "默认角色"
            });

            (DiagramSymbolKind symKind, double width, double height, string color) = kind switch
            {
                BpmNodeKind.StartEvent => (DiagramSymbolKind.BpmStart, 64, 64, "#52C41A"),
                BpmNodeKind.EndEvent => (DiagramSymbolKind.BpmEnd, 64, 64, "#FF4D4F"),
                BpmNodeKind.Decision => (DiagramSymbolKind.BpmDecision, 118, 78, "#FA8C16"),
                BpmNodeKind.Synchronization => (DiagramSymbolKind.BpmSynchronization, 92, 68, "#722ED1"),
                BpmNodeKind.SubProcess => (DiagramSymbolKind.BpmSubProcess, 178, 74, "#2F54EB"),
                BpmNodeKind.Resource => (DiagramSymbolKind.BpmResource, 152, 74, "#13C2C2"),
                _ => (DiagramSymbolKind.BpmProcess, 168, 68, "#1677FF")
            };

            diag?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = nodeId,
                Kind = symKind,
                X = x,
                Y = y,
                Width = width,
                Height = height,
                AccentColor = color
            });
        });

        return nodeId;
    }

    /// <summary>
    /// 更新业务流程节点名称、类型、责任角色、说明与关联数据对象。
    /// </summary>
    /// <param name="nodeId">节点稳定标识。</param>
    /// <param name="name">新名称。</param>
    /// <param name="performer">责任角色。</param>
    /// <param name="description">说明。</param>
    /// <param name="laneId">归属泳道标识。</param>
    public void UpdateBpmNode(string nodeId, string name, string performer, string description, string? laneId)
    {
        ExecuteEdit($"编辑流程节点 {name}", doc =>
        {
            BpmNode? node = doc.FindBpmNode(nodeId);
            if (node is null)
            {
                return;
            }

            node.Name = name;
            node.Performer = performer;
            node.Description = description;
            node.LaneId = laneId;
        });
    }

    /// <summary>
    /// 在两个业务流程节点间建立控制流或资源/数据流连线，并自动更新 BPM 图纸连线。
    /// </summary>
    /// <param name="flow">流程连线定义。</param>
    public void AddBpmFlow(BpmFlow flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ExecuteEdit($"新建流程连线 {flow.Label}", doc =>
        {
            BpmFlow copy = flow.Clone();
            doc.BpmFlows.Add(copy);
            foreach (Diagram diag in doc.Diagrams.Where(d => d.Kind == DiagramKind.BusinessProcess))
            {
                DiagramNodeSymbol? src = diag.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, copy.SourceNodeId, StringComparison.Ordinal));
                DiagramNodeSymbol? tgt = diag.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, copy.TargetNodeId, StringComparison.Ordinal));
                if (src is not null && tgt is not null)
                {
                    diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelRelationId = copy.Id,
                        SourceNodeSymbolId = src.Id,
                        TargetNodeSymbolId = tgt.Id,
                        StyleKind = copy.IsResourceFlow ? "BpmResourceFlow" : "BpmFlow",
                        Label = string.IsNullOrWhiteSpace(copy.Label) ? copy.ConditionExpression : copy.Label
                    });
                }
            }
        });
    }

    /// <summary>
    /// 删除指定 BPM 流程节点及其关联流转连线与图纸符号。
    /// </summary>
    /// <param name="nodeId">待删除节点稳定标识。</param>
    public void DeleteBpmNode(string nodeId)
    {
        ExecuteEdit("删除流程节点", doc =>
        {
            doc.BpmNodes.RemoveAll(n => string.Equals(n.Id, nodeId, StringComparison.Ordinal));
            var removedMembers = doc.BpmFlows.Where(f => f.SourceNodeId == nodeId || f.TargetNodeId == nodeId)
                .Select(f => f.Id).Append(nodeId).ToHashSet(StringComparer.Ordinal);
            doc.BpmExtendedCollections.RemoveAll(collection => removedMembers.Contains(collection.OwnerId ?? ""));
            foreach (var collection in doc.BpmExtendedCollections) collection.MemberIds.RemoveAll(removedMembers.Contains);
            doc.BpmFlows.RemoveAll(f =>
                string.Equals(f.SourceNodeId, nodeId, StringComparison.Ordinal)
                || string.Equals(f.TargetNodeId, nodeId, StringComparison.Ordinal));
            RemoveNodeSymbolsForModelObject(doc, nodeId);
        });
    }

    /// <summary>
    /// 新增面向对象 UML 分类器（类、接口、抽象类或枚举）并在 UML 类图中摆放三段式类框。
    /// </summary>
    /// <param name="name">类名。</param>
    /// <param name="displayName">中文显示名。</param>
    /// <param name="kind">分类器种类。</param>
    /// <param name="ns">命名空间。</param>
    /// <param name="diagramId">目标 UML 类图标识。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>新建分类器稳定标识。</returns>
    public string AddOomClassifier(
        string name,
        string displayName,
        OomClassifierKind kind,
        string ns,
        string? diagramId,
        double x,
        double y)
    {
        string id = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新建 UML {kind} {name}", doc =>
        {
            OomClassifier cls = new()
            {
                Id = id,
                Namespace = string.IsNullOrWhiteSpace(ns) ? "Enterprise.Domain" : ns,
                DisplayName = displayName,
                Name = name,
                Kind = kind,
                Attributes = kind == OomClassifierKind.Enum
                    ? [new OomAttribute { Name = "Default", DataType = "int" }]
                    : [new OomAttribute { Name = "Id", DataType = "long", Visibility = OomVisibility.Public }],
                Operations = kind == OomClassifierKind.Enum
                    ? []
                    : [new OomOperation { Name = "Execute", ReturnType = "void", Visibility = OomVisibility.Public }]
            };
            doc.OomClassifiers.Add(cls);

            Diagram? diag = ResolveTypedDiagram(doc, diagramId, DiagramKind.UmlClass, "OOM · UML 类图");
            diag?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = id,
                Kind = DiagramSymbolKind.UmlClassifier,
                X = x,
                Y = y,
                Width = 256,
                Height = 148,
                AccentColor = kind == OomClassifierKind.Interface ? "#13C2C2" : kind == OomClassifierKind.Enum ? "#FA8C16" : "#2F54EB"
            });
        });

        return id;
    }

    /// <summary>
    /// 更新 UML 分类器的名称、命名空间、种类及注释。
    /// </summary>
    /// <param name="classifierId">分类器标识。</param>
    /// <param name="name">新类名。</param>
    /// <param name="displayName">新显示名。</param>
    /// <param name="ns">命名空间。</param>
    /// <param name="kind">分类器种类。</param>
    /// <param name="comment">注释。</param>
    public void UpdateOomClassifier(
        string classifierId,
        string name,
        string displayName,
        string ns,
        OomClassifierKind kind,
        string comment)
    {
        ExecuteEdit($"编辑 UML 分类器 {name}", doc =>
        {
            OomClassifier? cls = doc.FindOomClassifier(classifierId);
            if (cls is null)
            {
                return;
            }

            cls.Name = name;
            cls.DisplayName = displayName;
            cls.Namespace = ns;
            cls.Kind = kind;
            cls.Comment = comment;
        });
    }

    /// <summary>
    /// 为 UML 分类器新增一个属性/字段或枚举成员。
    /// </summary>
    /// <param name="classifierId">分类器稳定标识。</param>
    /// <param name="attribute">属性对象。</param>
    public void AddOomAttribute(string classifierId, OomAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        ExecuteEdit($"添加类属性 {attribute.Name}", doc =>
        {
            doc.FindOomClassifier(classifierId)?.Attributes.Add(attribute.Clone());
        });
    }

    /// <summary>
    /// 为 UML 分类器新增一个方法操作。
    /// </summary>
    /// <param name="classifierId">分类器稳定标识。</param>
    /// <param name="operation">方法对象。</param>
    public void AddOomOperation(string classifierId, OomOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ExecuteEdit($"添加类方法 {operation.Name}", doc =>
        {
            doc.FindOomClassifier(classifierId)?.Operations.Add(operation.Clone());
        });
    }

    /// <summary>
    /// 在两个 UML 分类器之间添加关系（继承、实现、关联、聚合、组合、依赖）并在类图连线。
    /// </summary>
    /// <param name="relationship">UML 关系定义。</param>
    public void AddOomRelationship(OomRelationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ExecuteEdit($"新建 UML {relationship.Kind} 关系", doc =>
        {
            OomRelationship copy = relationship.Clone();
            doc.OomRelationships.Add(copy);
            foreach (Diagram diag in doc.Diagrams.Where(d => d.Kind == DiagramKind.UmlClass))
            {
                DiagramNodeSymbol? src = diag.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, copy.SourceClassifierId, StringComparison.Ordinal));
                DiagramNodeSymbol? tgt = diag.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, copy.TargetClassifierId, StringComparison.Ordinal));
                if (src is not null && tgt is not null)
                {
                    diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelRelationId = copy.Id,
                        SourceNodeSymbolId = src.Id,
                        TargetNodeSymbolId = tgt.Id,
                        StyleKind = $"Uml{copy.Kind}",
                        Label = copy.Name,
                        SourceCardinality = copy.SourceMultiplicity,
                        TargetCardinality = copy.TargetMultiplicity
                    });
                }
            }
        });
    }

    /// <summary>
    /// 删除指定 UML 分类器及其全部关系和图纸符号。
    /// </summary>
    /// <param name="classifierId">待删除分类器标识。</param>
    public void DeleteOomClassifier(string classifierId)
    {
        ExecuteEdit("删除 UML 分类器", doc =>
        {
            doc.OomClassifiers.RemoveAll(c => string.Equals(c.Id, classifierId, StringComparison.Ordinal));
            doc.OomRelationships.RemoveAll(r =>
                string.Equals(r.SourceClassifierId, classifierId, StringComparison.Ordinal)
                || string.Equals(r.TargetClassifierId, classifierId, StringComparison.Ordinal));
            RemoveNodeSymbolsForModelObject(doc, classifierId);
        });
    }

    /// <summary>
    /// 查找与目标类型匹配的图纸，若不存在则自动创建一张。
    /// </summary>
    /// <param name="doc">模型文档。</param>
    /// <param name="preferredDiagramId">优先指定的图纸标识。</param>
    /// <param name="requiredKind">所需图纸类别。</param>
    /// <param name="defaultName">自动创建时的默认图纸名。</param>
    /// <returns>目标图纸实例。</returns>
    private static Diagram? ResolveTypedDiagram(ModelDocument doc, string? preferredDiagramId, DiagramKind requiredKind, string defaultName)
    {
        if (!string.IsNullOrWhiteSpace(preferredDiagramId))
        {
            Diagram? preferred = doc.FindDiagram(preferredDiagramId);
            if (preferred is not null && preferred.Kind == requiredKind)
            {
                return preferred;
            }
        }

        Diagram? match = doc.Diagrams.FirstOrDefault(d => d.Kind == requiredKind);
        if (match is null)
        {
            match = new Diagram
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = defaultName,
                Kind = requiredKind
            };
            doc.Diagrams.Add(match);
        }

        return match;
    }

    /// <summary>
    /// 从全部图纸移除指向指定领域对象的通用节点符号及相关连线符号。
    /// </summary>
    /// <param name="doc">模型文档。</param>
    /// <param name="modelObjectId">已删除的领域对象标识。</param>
    private static void RemoveNodeSymbolsForModelObject(ModelDocument doc, string modelObjectId)
    {
        foreach (Diagram diag in doc.Diagrams)
        {
            HashSet<string> removedIds = diag.NodeSymbols
                .Where(n => string.Equals(n.ModelObjectId, modelObjectId, StringComparison.Ordinal))
                .Select(n => n.Id)
                .ToHashSet(StringComparer.Ordinal);
            diag.NodeSymbols.RemoveAll(n => removedIds.Contains(n.Id));
            diag.EdgeSymbols.RemoveAll(e =>
                removedIds.Contains(e.SourceNodeSymbolId) || removedIds.Contains(e.TargetNodeSymbolId));
        }
    }

    /// <summary>
    /// 格式化概念基数简写记号。
    /// </summary>
    /// <param name="kind">基数类型。</param>
    /// <returns>基数文本。</returns>
    private static string FormatCardinalityShort(CardinalityKind kind)
    {
        return kind switch
        {
            CardinalityKind.ZeroOrOne => "0..1",
            CardinalityKind.ExactlyOne => "1..1",
            CardinalityKind.OneOrMany => "1..*",
            _ => "0..*"
        };
    }

    /// <summary>
    /// 在指定图纸精确坐标处创建自由符号或批注元素（Note、TitleBlock、PackageBox、Area、矢量图形等）。
    /// </summary>
    /// <param name="diagramId">目标图纸稳定标识。</param>
    /// <param name="kind">自由符号或批注类别。</param>
    /// <param name="x">左上角逻辑横坐标。</param>
    /// <param name="y">左上角逻辑纵坐标。</param>
    /// <param name="title">可选自定义标题。</param>
    /// <param name="text">可选自定义正文内容。</param>
    /// <returns>新建自由符号的稳定标识。</returns>
    public string AddAnnotation(
        string diagramId,
        DiagramAnnotationKind kind,
        double x,
        double y,
        string? title = null,
        string? text = null)
    {
        string id = Guid.NewGuid().ToString("N");
        (double width, double height, string defaultTitle, string defaultText, string fill, string stroke) = kind switch
        {
            DiagramAnnotationKind.TitleBlock => (280d, 108d, Document.DisplayName, "版本: v1.0 | 作者: Architect", "#F0F5FF", "#2F54EB"),
            DiagramAnnotationKind.PackageBox => (220d, 140d, "新建包 (Package)", "点击右侧属性面板编辑包名", "#FFFBE6", "#D48806"),
            DiagramAnnotationKind.ArchitectureArea => (340d, 220d, "业务架构分区 (Area)", "用于框选分组相关表或流程节点", "#F6FFED", "#52C41A"),
            DiagramAnnotationKind.FileObject => (170d, 82d, "design-spec.md", "外部参考文档附件", "#F9F0FF", "#722ED1"),
            DiagramAnnotationKind.FreeText => (180d, 44d, "自由标注文本", "双击编辑标注说明", "#00000000", "#8C8C8C"),
            DiagramAnnotationKind.Rectangle => (160d, 96d, "矩形", string.Empty, "#E6F4FF", "#1677FF"),
            DiagramAnnotationKind.RoundedRectangle => (160d, 96d, "圆角矩形", string.Empty, "#E6FFFB", "#13C2C2"),
            DiagramAnnotationKind.Ellipse => (144d, 88d, "椭圆", string.Empty, "#FFF0F6", "#EB2F96"),
            DiagramAnnotationKind.Line => (180d, 48d, string.Empty, string.Empty, "#00000000", "#262626"),
            DiagramAnnotationKind.Arc => (160d, 84d, string.Empty, string.Empty, "#00000000", "#1677FF"),
            DiagramAnnotationKind.Polyline => (190d, 90d, string.Empty, string.Empty, "#00000000", "#722ED1"),
            _ => (196d, 104d, "注释便签", "双击或在右侧面板编辑业务注释内容", "#FFFBE6", "#FAAD14")
        };

        ExecuteEdit($"添加自由符号 {kind}", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId) ?? doc.Diagrams.FirstOrDefault();
            diagram?.Annotations.Add(new DiagramAnnotation
            {
                Id = id,
                Kind = kind,
                Title = title ?? defaultTitle,
                Text = text ?? defaultText,
                X = Math.Round(x, 1),
                Y = Math.Round(y, 1),
                Width = width,
                Height = height,
                FillColor = fill,
                StrokeColor = stroke
            });
        });

        return id;
    }

    /// <summary>
    /// 更新图纸中指定自由符号或批注的标题、正文及颜色样式。
    /// </summary>
    /// <param name="diagramId">图纸稳定标识。</param>
    /// <param name="annotationId">批注稳定标识。</param>
    /// <param name="title">新标题。</param>
    /// <param name="text">新正文内容。</param>
    /// <param name="fillColor">可选新填充色。</param>
    /// <param name="strokeColor">可选新描边色。</param>
    public void UpdateAnnotation(
        string diagramId,
        string annotationId,
        string title,
        string text,
        string? fillColor = null,
        string? strokeColor = null)
    {
        ExecuteEdit("更新批注与自由符号", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            DiagramAnnotation? ann = diagram?.Annotations.FirstOrDefault(a => string.Equals(a.Id, annotationId, StringComparison.Ordinal));
            if (ann is null)
            {
                return;
            }

            ann.Title = title;
            ann.Text = text;
            if (!string.IsNullOrWhiteSpace(fillColor))
            {
                ann.FillColor = fillColor;
            }

            if (!string.IsNullOrWhiteSpace(strokeColor))
            {
                ann.StrokeColor = strokeColor;
            }
        });
    }

    /// <summary>
    /// 移动指定自由符号或批注的新坐标。
    /// </summary>
    /// <param name="diagramId">图纸标识。</param>
    /// <param name="annotationId">批注标识。</param>
    /// <param name="x">新横坐标。</param>
    /// <param name="y">新纵坐标。</param>
    public void MoveAnnotation(string diagramId, string annotationId, double x, double y)
    {
        ExecuteEdit("移动批注符号", doc =>
        {
            DiagramAnnotation? ann = doc.FindDiagram(diagramId)?.Annotations
                .FirstOrDefault(a => string.Equals(a.Id, annotationId, StringComparison.Ordinal));
            if (ann is not null)
            {
                ann.X = Math.Round(x, 1);
                ann.Y = Math.Round(y, 1);
            }
        });
    }

    /// <summary>
    /// 删除图纸中的指定自由符号或批注，同时级联移除指向该符号的批注虚线。
    /// </summary>
    /// <param name="diagramId">图纸标识。</param>
    /// <param name="annotationId">批注标识。</param>
    public void DeleteAnnotation(string diagramId, string annotationId)
    {
        ExecuteEdit("删除批注符号", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is null)
            {
                return;
            }

            diagram.Annotations.RemoveAll(a => string.Equals(a.Id, annotationId, StringComparison.Ordinal));
            diagram.NoteLinks.RemoveAll(l =>
                string.Equals(l.SourceId, annotationId, StringComparison.Ordinal)
                || string.Equals(l.TargetId, annotationId, StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// 在任意两个图元或批注之间创建一条批注虚线（NoteLink）。
    /// </summary>
    /// <param name="diagramId">图纸标识。</param>
    /// <param name="sourceId">起点符号或批注标识。</param>
    /// <param name="targetId">终点符号或批注标识。</param>
    /// <param name="label">可选标注文本。</param>
    /// <returns>新建批注连线标识。</returns>
    public string AddNoteLink(string diagramId, string sourceId, string targetId, string label = "")
    {
        string id = Guid.NewGuid().ToString("N");
        ExecuteEdit("添加批注连接线", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is null || string.Equals(sourceId, targetId, StringComparison.Ordinal))
            {
                return;
            }

            diagram.NoteLinks.Add(new NoteLinkSymbol
            {
                Id = id,
                SourceId = sourceId,
                TargetId = targetId,
                Label = label
            });
        });

        return id;
    }

    /// <summary>
    /// 统一缩放图纸中的任意表符号、通用节点符号或自由批注图形（支持八点控点拖拽缩放）。
    /// </summary>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="symbolId">符号或批注稳定标识。</param>
    /// <param name="x">新左上角 X。</param>
    /// <param name="y">新左上角 Y。</param>
    /// <param name="width">新宽度（最小 40）。</param>
    /// <param name="height">新高度（最小 28）。</param>
    public void ResizeSymbol(string diagramId, string symbolId, double x, double y, double width, double height)
    {
        double clampedW = Math.Max(40, Math.Round(width, 1));
        double clampedH = Math.Max(28, Math.Round(height, 1));
        double roundedX = Math.Round(x, 1);
        double roundedY = Math.Round(y, 1);

        ExecuteEdit("调整图元尺寸", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is null)
            {
                return;
            }

            TableSymbol? tableSym = diagram.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
            if (tableSym is not null)
            {
                var previous = (tableSym.X, tableSym.Y, tableSym.Width, tableSym.Height);
                TransformConnectedAnchors(diagram, tableSym.Id, p => ManualRelationshipPath.Reframe(p, previous, (roundedX, roundedY, clampedW, clampedH)));
                tableSym.X = roundedX;
                tableSym.Y = roundedY;
                tableSym.Width = clampedW;
                tableSym.Height = clampedH;
                return;
            }

            DiagramNodeSymbol? nodeSym = diagram.NodeSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
            if (nodeSym is not null)
            {
                var previous = (nodeSym.X, nodeSym.Y, nodeSym.Width, nodeSym.Height);
                TransformConnectedAnchors(diagram, nodeSym.Id, p => ManualRelationshipPath.Reframe(p, previous, (roundedX, roundedY, clampedW, clampedH)));
                nodeSym.X = roundedX;
                nodeSym.Y = roundedY;
                nodeSym.Width = clampedW;
                nodeSym.Height = clampedH;
                PositionAttachedEvents(diagram);
                return;
            }

            DiagramAnnotation? ann = diagram.Annotations.FirstOrDefault(a => string.Equals(a.Id, symbolId, StringComparison.Ordinal));
            if (ann is not null)
            {
                ann.X = roundedX;
                ann.Y = roundedY;
                ann.Width = clampedW;
                ann.Height = clampedH;
            }
        });
    }

    /// <summary>
    /// 将框选的多图元移动合并为单条原子可撤销命令，支持表符号、通用节点符号与批注混合拖拽。
    /// </summary>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="positions">符号 ID 到新坐标 <c>(X, Y)</c> 的映射字典。</param>
    public void MoveMultipleSymbols(string diagramId, IReadOnlyDictionary<string, (double X, double Y)> positions)
    {
        if (positions is null || positions.Count == 0)
        {
            return;
        }

        ExecuteEdit($"批量移动 {positions.Count} 个图元", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is null)
            {
                return;
            }

            foreach (TableSymbol sym in diagram.TableSymbols)
            {
                if (positions.TryGetValue(sym.Id, out (double X, double Y) pos))
                {
                    double rx = Math.Round(pos.X, 1);
                    double ry = Math.Round(pos.Y, 1);
                    double dx = rx - sym.X;
                    double dy = ry - sym.Y;
                    sym.X = rx;
                    sym.Y = ry;
                    TranslateConnectedAnchors(diagram, sym.Id, dx, dy);
                }
            }

            foreach (DiagramNodeSymbol sym in diagram.NodeSymbols)
            {
                if (positions.TryGetValue(sym.Id, out (double X, double Y) pos))
                {
                    double rx = Math.Round(pos.X, 1);
                    double ry = Math.Round(pos.Y, 1);
                    double dx = rx - sym.X;
                    double dy = ry - sym.Y;
                    sym.X = rx;
                    sym.Y = ry;
                    TranslateConnectedAnchors(diagram, sym.Id, dx, dy);
                }
            }

            foreach (DiagramAnnotation ann in diagram.Annotations)
            {
                if (positions.TryGetValue(ann.Id, out (double X, double Y) pos))
                {
                    ann.X = Math.Round(pos.X, 1);
                    ann.Y = Math.Round(pos.Y, 1);
                }
            }
            PositionAttachedEvents(diagram);
        });
    }

    /// <summary>
    /// 对选中的多个图元执行对齐或等距分布操作（左对齐、右对齐、顶对齐、底对齐、水平居中、垂直居中、水平分布、垂直分布）。
    /// </summary>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="symbolIds">参与对齐的符号稳定标识列表。</param>
    /// <param name="alignmentMode">对齐模式（<c>Left</c>/<c>Right</c>/<c>Top</c>/<c>Bottom</c>/<c>CenterX</c>/<c>CenterY</c>/<c>DistributeH</c>/<c>DistributeV</c>）。</param>
    public void AlignSymbols(string diagramId, IReadOnlyList<string> symbolIds, string alignmentMode)
    {
        if (symbolIds is null || symbolIds.Count < 2)
        {
            return;
        }

        ExecuteEdit($"图元对齐 ({alignmentMode})", doc =>
        {
            Diagram? diagram = doc.FindDiagram(diagramId);
            if (diagram is null)
            {
                return;
            }

            HashSet<string> targetSet = new(symbolIds, StringComparer.Ordinal);
            List<(Action<double, double> SetPos, double X, double Y, double W, double H)> items = [];

            foreach (TableSymbol s in diagram.TableSymbols.Where(s => targetSet.Contains(s.Id)))
            {
                items.Add(((nx, ny) =>
                {
                    double x = Math.Round(nx, 1), y = Math.Round(ny, 1);
                    TranslateConnectedAnchors(diagram, s.Id, x - s.X, y - s.Y);
                    s.X = x;
                    s.Y = y;
                }, s.X, s.Y, s.Width, s.Height));
            }

            foreach (DiagramNodeSymbol s in diagram.NodeSymbols.Where(s => targetSet.Contains(s.Id)))
            {
                items.Add(((nx, ny) =>
                {
                    double x = Math.Round(nx, 1), y = Math.Round(ny, 1);
                    TranslateConnectedAnchors(diagram, s.Id, x - s.X, y - s.Y);
                    s.X = x;
                    s.Y = y;
                }, s.X, s.Y, s.Width, s.Height));
            }

            foreach (DiagramAnnotation a in diagram.Annotations.Where(a => targetSet.Contains(a.Id)))
            {
                items.Add(((nx, ny) => { a.X = Math.Round(nx, 1); a.Y = Math.Round(ny, 1); }, a.X, a.Y, a.Width, a.Height));
            }

            if (items.Count < 2)
            {
                return;
            }

            switch (alignmentMode)
            {
                case "Left":
                    double minX = items.Min(i => i.X);
                    foreach (var item in items) item.SetPos(minX, item.Y);
                    break;
                case "Right":
                    double maxRight = items.Max(i => i.X + i.W);
                    foreach (var item in items) item.SetPos(maxRight - item.W, item.Y);
                    break;
                case "Top":
                    double minY = items.Min(i => i.Y);
                    foreach (var item in items) item.SetPos(item.X, minY);
                    break;
                case "Bottom":
                    double maxBottom = items.Max(i => i.Y + i.H);
                    foreach (var item in items) item.SetPos(item.X, maxBottom - item.H);
                    break;
                case "CenterX":
                    double avgCenterX = items.Average(i => i.X + i.W / 2d);
                    foreach (var item in items) item.SetPos(avgCenterX - item.W / 2d, item.Y);
                    break;
                case "CenterY":
                    double avgCenterY = items.Average(i => i.Y + i.H / 2d);
                    foreach (var item in items) item.SetPos(item.X, avgCenterY - item.H / 2d);
                    break;
                case "DistributeH" when items.Count >= 3:
                    var orderedX = items.OrderBy(i => i.X).ToList();
                    double firstX = orderedX[0].X;
                    double lastX = orderedX[^1].X;
                    double stepX = (lastX - firstX) / (orderedX.Count - 1);
                    for (int i = 1; i < orderedX.Count - 1; i++)
                    {
                        orderedX[i].SetPos(firstX + stepX * i, orderedX[i].Y);
                    }
                    break;
                case "DistributeV" when items.Count >= 3:
                    var orderedY = items.OrderBy(i => i.Y).ToList();
                    double firstY = orderedY[0].Y;
                    double lastY = orderedY[^1].Y;
                    double stepY = (lastY - firstY) / (orderedY.Count - 1);
                    for (int i = 1; i < orderedY.Count - 1; i++)
                    {
                        orderedY[i].SetPos(orderedY[i].X, firstY + stepY * i);
                    }
                    break;
            }
            PositionAttachedEvents(diagram);
        });
    }

    /// <summary>
    /// 通过画布拖拽连线操作，根据当前连线工具模式在源图元与目标图元之间建立真实的领域关系与图纸连线。
    /// 支持 PDM 外键（自动迁移外键列）、CDM 1:N/M:N、LDM 关系、BPM 控制流/资源流、UML 六类关系、EAM 架构关联与批注虚线。
    /// </summary>
    /// <param name="diagramId">目标图纸稳定标识。</param>
    /// <param name="sourceSymbolId">拖拽起点图元稳定标识。</param>
    /// <param name="targetSymbolId">拖拽终点图元稳定标识。</param>
    /// <param name="edgeToolKind">连线工具类型名称。</param>
    /// <returns>成功创建的领域关系或连线标识；若源/目标不匹配则返回 <c>null</c>。</returns>
    public string? CreateEdgeByDrag(string diagramId, string sourceSymbolId, string targetSymbolId, string edgeToolKind)
    {
        if (string.IsNullOrWhiteSpace(sourceSymbolId)
            || string.IsNullOrWhiteSpace(targetSymbolId)
            || string.Equals(sourceSymbolId, targetSymbolId, StringComparison.Ordinal))
        {
            return null;
        }

        // 批注虚线允许连接图纸上任意两个图元或批注
        if (string.Equals(edgeToolKind, "NoteLink", StringComparison.OrdinalIgnoreCase))
        {
            return AddNoteLink(diagramId, sourceSymbolId, targetSymbolId);
        }

        Diagram? previewDiag = Document.FindDiagram(diagramId);
        if (previewDiag is null)
        {
            return null;
        }

        // 1. PDM 表之间拖拽创建外键（源为子表，目标为父表，符合 Reference 拖线习惯）
        TableSymbol? srcTableSym = previewDiag.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, sourceSymbolId, StringComparison.Ordinal));
        TableSymbol? tgtTableSym = previewDiag.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, targetSymbolId, StringComparison.Ordinal));
        if (srcTableSym is not null && tgtTableSym is not null && string.Equals(edgeToolKind, "PdmReference", StringComparison.OrdinalIgnoreCase))
        {
            Table? previewParent = Document.FindTable(tgtTableSym.TableId);
            if (previewParent is null || previewParent.Columns.Count == 0)
            {
                return null;
            }

            string fkId = Guid.NewGuid().ToString("N");
            ExecuteEdit("拖拽建立物理外键引用", doc =>
            {
                Diagram? diag = doc.FindDiagram(diagramId);
                Table? childTable = doc.FindTable(srcTableSym.TableId);
                Table? parentTable = doc.FindTable(tgtTableSym.TableId);
                if (diag is null || childTable is null || parentTable is null || parentTable.Columns.Count == 0)
                {
                    return;
                }

                TableKey? parentPk = parentTable.GetPrimaryKey();
                if (parentPk is null || parentPk.ColumnIds.Count == 0)
                {
                    // 父表尚未设定主键时，按 规范自动将首列升格为主键以保证外键引用合法
                    Column firstCol = parentTable.Columns[0];
                    firstCol.IsNullable = false;
                    parentPk = new TableKey
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = $"PK_{parentTable.Code}",
                        IsPrimary = true,
                        ColumnIds = [firstCol.Id]
                    };
                    parentTable.Keys.Add(parentPk);
                }

                List<Column> parentCols = parentPk.ColumnIds
                    .Select(parentTable.FindColumn)
                    .Where(c => c is not null)
                    .Cast<Column>()
                    .ToList();

                if (parentCols.Count == 0)
                {
                    return;
                }

                List<ForeignKeyColumnPair> pairs = [];
                foreach (Column pCol in parentCols)
                {
                    // 仅复用子表中已存在的非主键匹配列（或已带父表前缀的列），避免误将子表自增主键 Id 当作外键列
                    string preferredFkCode = string.Equals(pCol.Code, "Id", StringComparison.OrdinalIgnoreCase)
                        ? $"{parentTable.Code}Id"
                        : pCol.Code;

                    Column? existingChildCol = childTable.Columns.FirstOrDefault(c =>
                        string.Equals(c.Code, preferredFkCode, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(c.Code, $"{parentTable.Code}_{pCol.Code}", StringComparison.OrdinalIgnoreCase)
                        || (!childTable.IsPrimaryKeyColumn(c.Id) && string.Equals(c.Code, pCol.Code, StringComparison.OrdinalIgnoreCase)));

                    if (existingChildCol is null)
                    {
                        string migratedCode = preferredFkCode;
                        if (childTable.Columns.Any(c => string.Equals(c.Code, migratedCode, StringComparison.OrdinalIgnoreCase)))
                        {
                            migratedCode = $"{parentTable.Code}_{pCol.Code}";
                        }

                        existingChildCol = new Column
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            DisplayName = $"{parentTable.DisplayName}{pCol.DisplayName}",
                            Code = migratedCode,
                            LogicalType = pCol.LogicalType,
                            Length = pCol.Length,
                            Precision = pCol.Precision,
                            Scale = pCol.Scale,
                            IsNullable = true,
                            Comment = $"自动迁移自 {parentTable.Code}.{pCol.Code}"
                        };
                        childTable.Columns.Add(existingChildCol);
                        ResizeSymbolsForTable(doc, childTable);
                    }

                    pairs.Add(new ForeignKeyColumnPair
                    {
                        ParentColumnId = pCol.Id,
                        ChildColumnId = existingChildCol.Id
                    });
                }

                string constraintName = $"FK_{childTable.Code}_{parentTable.Code}";
                int suffix = 2;
                while (doc.ForeignKeys.Any(f => string.Equals(f.ConstraintName, constraintName, StringComparison.OrdinalIgnoreCase)))
                {
                    constraintName = $"FK_{childTable.Code}_{parentTable.Code}_{suffix++}";
                }

                ForeignKey newFk = new()
                {
                    Id = fkId,
                    DisplayName = $"{childTable.DisplayName}→{parentTable.DisplayName}",
                    ConstraintName = constraintName,
                    ParentTableId = parentTable.Id,
                    ChildTableId = childTable.Id,
                    TargetKeyId = parentPk?.Id ?? string.Empty,
                    ColumnPairs = pairs,
                    UpdateAction = ReferentialAction.NoAction,
                    DeleteAction = ReferentialAction.Restrict
                };
                doc.ForeignKeys.Add(newFk);
                diag.ForeignKeySymbols.Add(new ForeignKeySymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ForeignKeyId = fkId,
                    SourceTableSymbolId = sourceSymbolId,
                    TargetTableSymbolId = targetSymbolId
                });
            });

            return fkId;
        }

        // 2. 通用多模型节点之间拖拽建立连线（CDM / LDM / BPM / OOM / UML 扩展 / XSM / EAM / PRJ）
        DiagramNodeSymbol? srcNode = previewDiag.NodeSymbols.FirstOrDefault(n => string.Equals(n.Id, sourceSymbolId, StringComparison.Ordinal));
        DiagramNodeSymbol? tgtNode = previewDiag.NodeSymbols.FirstOrDefault(n => string.Equals(n.Id, targetSymbolId, StringComparison.Ordinal));
        if (srcNode is null || tgtNode is null)
        {
            return null;
        }

        if (edgeToolKind is "BpmMessageFlow" or "BpmConversationLink")
            return ConnectBpmCommunication(previewDiag, srcNode, tgtNode, edgeToolKind);
        if (edgeToolKind is "BpmFlow" or "BpmResourceFlow" or "BpmExtendedDependency" && !CanConnectBpmFlow(previewDiag, srcNode, tgtNode, edgeToolKind))
            return null;

        OomRelationKind? useCaseKind = null;
        if (previewDiag.Kind == DiagramKind.UmlUseCase)
        {
            useCaseKind = (srcNode.Kind, tgtNode.Kind, edgeToolKind) switch
            {
                (DiagramSymbolKind.UmlActor, DiagramSymbolKind.UmlUseCase, "UmlAssociation" or "UmlUseCaseAssociation")
                    or (DiagramSymbolKind.UmlUseCase, DiagramSymbolKind.UmlActor, "UmlAssociation" or "UmlUseCaseAssociation") => OomRelationKind.UseCaseAssociation,
                (DiagramSymbolKind.UmlUseCase, DiagramSymbolKind.UmlUseCase, "UmlInclude") => OomRelationKind.Include,
                (DiagramSymbolKind.UmlUseCase, DiagramSymbolKind.UmlUseCase, "UmlExtend") => OomRelationKind.Extend,
                (DiagramSymbolKind.UmlUseCase, DiagramSymbolKind.UmlUseCase, "UmlDependency" or "UmlAssociation") => OomRelationKind.Dependency,
                _ => null
            };
            if (useCaseKind == null) return null;
        }

        string relId = Guid.NewGuid().ToString("N");
        ExecuteEdit($"拖拽连线 ({edgeToolKind})", doc =>
        {
            Diagram? diag = doc.FindDiagram(diagramId);
            if (diag is null)
            {
                return;
            }

            if (edgeToolKind is "CdmInheritance" or "LdmInheritance")
            {
                bool isCdm = edgeToolKind == "CdmInheritance";
                DiagramSymbolKind entityKind = isCdm ? DiagramSymbolKind.ConceptualEntity : DiagramSymbolKind.LogicalEntity;

                // 情况 1：从子实体拖到已有 ISA 继承枢纽 → 向该继承层次追加新子实体（经典多子类拖线手感）
                if (srcNode.Kind == entityKind && tgtNode.Kind == DiagramSymbolKind.InheritanceHub)
                {
                    string hubInhId = tgtNode.ModelObjectId;
                    if (isCdm)
                    {
                        ConceptualInheritance? existingInh = doc.ConceptualInheritances.FirstOrDefault(i => string.Equals(i.Id, hubInhId, StringComparison.Ordinal));
                        if (existingInh is not null && !string.Equals(existingInh.ParentEntityId, srcNode.ModelObjectId, StringComparison.Ordinal))
                        {
                            if (!existingInh.ChildEntityIds.Contains(srcNode.ModelObjectId))
                            {
                                existingInh.ChildEntityIds.Add(srcNode.ModelObjectId);
                            }

                            if (!diag.EdgeSymbols.Any(e => string.Equals(e.ModelRelationId, hubInhId, StringComparison.Ordinal)
                                && string.Equals(e.SourceNodeSymbolId, srcNode.Id, StringComparison.Ordinal)
                                && string.Equals(e.TargetNodeSymbolId, tgtNode.Id, StringComparison.Ordinal)))
                            {
                                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                                {
                                    Id = Guid.NewGuid().ToString("N"),
                                    ModelRelationId = hubInhId,
                                    SourceNodeSymbolId = srcNode.Id,
                                    TargetNodeSymbolId = tgtNode.Id,
                                    StyleKind = "InheritanceLink"
                                });
                            }
                            relId = hubInhId;
                        }
                    }
                    else
                    {
                        LogicalInheritance? existingInh = doc.LogicalInheritances.FirstOrDefault(i => string.Equals(i.Id, hubInhId, StringComparison.Ordinal));
                        if (existingInh is not null && !string.Equals(existingInh.ParentEntityId, srcNode.ModelObjectId, StringComparison.Ordinal))
                        {
                            if (!existingInh.ChildEntityIds.Contains(srcNode.ModelObjectId))
                            {
                                existingInh.ChildEntityIds.Add(srcNode.ModelObjectId);
                            }

                            if (!diag.EdgeSymbols.Any(e => string.Equals(e.ModelRelationId, hubInhId, StringComparison.Ordinal)
                                && string.Equals(e.SourceNodeSymbolId, srcNode.Id, StringComparison.Ordinal)
                                && string.Equals(e.TargetNodeSymbolId, tgtNode.Id, StringComparison.Ordinal)))
                            {
                                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                                {
                                    Id = Guid.NewGuid().ToString("N"),
                                    ModelRelationId = hubInhId,
                                    SourceNodeSymbolId = srcNode.Id,
                                    TargetNodeSymbolId = tgtNode.Id,
                                    StyleKind = "InheritanceLink"
                                });
                            }
                            relId = hubInhId;
                        }
                    }
                    return;
                }

                // 情况 2：从子实体拖到父实体 → 新建继承对象与居中 ISA 枢纽并连接子→枢纽→父
                if (srcNode.Kind == entityKind && tgtNode.Kind == entityKind)
                {
                    string hubId = Guid.NewGuid().ToString("N");
                    double midX = (srcNode.X + srcNode.Width / 2.0 + tgtNode.X + tgtNode.Width / 2.0) / 2.0 - 38;
                    double midY = (srcNode.Y + srcNode.Height / 2.0 + tgtNode.Y + tgtNode.Height / 2.0) / 2.0 - 22;

                    if (isCdm)
                    {
                        string parentName = doc.FindConceptualEntity(tgtNode.ModelObjectId)?.DisplayName ?? "父实体";
                        ConceptualInheritance inh = new()
                        {
                            Id = relId,
                            Name = $"{parentName}继承",
                            ParentEntityId = tgtNode.ModelObjectId,
                            ChildEntityIds = [srcNode.ModelObjectId]
                        };
                        doc.ConceptualInheritances.Add(inh);
                    }
                    else
                    {
                        string parentName = doc.FindLogicalEntity(tgtNode.ModelObjectId)?.DisplayName ?? "父实体";
                        LogicalInheritance inh = new()
                        {
                            Id = relId,
                            Name = $"{parentName}继承",
                            ParentEntityId = tgtNode.ModelObjectId,
                            ChildEntityIds = [srcNode.ModelObjectId]
                        };
                        doc.LogicalInheritances.Add(inh);
                    }

                    diag.NodeSymbols.Add(new DiagramNodeSymbol
                    {
                        Id = hubId,
                        ModelObjectId = relId,
                        Kind = DiagramSymbolKind.InheritanceHub,
                        X = midX,
                        Y = midY,
                        Width = 76,
                        Height = 44,
                        AccentColor = "#D97706"
                    });
                    diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelRelationId = relId,
                        SourceNodeSymbolId = hubId,
                        TargetNodeSymbolId = tgtNode.Id,
                        StyleKind = "Inheritance",
                        Label = "泛化"
                    });
                    diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelRelationId = relId,
                        SourceNodeSymbolId = srcNode.Id,
                        TargetNodeSymbolId = hubId,
                        StyleKind = "InheritanceLink"
                    });
                }
                return;
            }

            if (edgeToolKind is "CdmRelationship" or "CdmManyToMany")
            {
                bool isM2N = string.Equals(edgeToolKind, "CdmManyToMany", StringComparison.Ordinal);
                ConceptualRelationship rel = new()
                {
                    Id = relId,
                    DisplayName = isM2N ? "多对多关联 (M:N)" : "一对多关联 (1:N)",
                    Code = $"REL_{doc.ConceptualRelationships.Count + 1}",
                    EntityOneId = srcNode.ModelObjectId,
                    EntityTwoId = tgtNode.ModelObjectId,
                    OneToTwoCardinality = isM2N ? CardinalityKind.ZeroOrMany : CardinalityKind.ZeroOrMany,
                    TwoToOneCardinality = isM2N ? CardinalityKind.ZeroOrMany : CardinalityKind.ExactlyOne
                };
                doc.ConceptualRelationships.Add(rel);
                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = relId,
                    SourceNodeSymbolId = sourceSymbolId,
                    TargetNodeSymbolId = targetSymbolId,
                    StyleKind = isM2N ? "CdmManyToMany" : "CdmRelation",
                    Label = rel.DisplayName,
                    SourceCardinality = isM2N ? "0..*" : "1..1",
                    TargetCardinality = "0..*"
                });
                return;
            }

            if (edgeToolKind == "LdmRelationship")
            {
                LogicalRelationship rel = new()
                {
                    Id = relId,
                    DisplayName = "逻辑外键关系",
                    Code = $"LREL_{doc.LogicalRelationships.Count + 1}",
                    ParentEntityId = tgtNode.ModelObjectId,
                    ChildEntityId = srcNode.ModelObjectId,
                    ParentCardinality = CardinalityKind.ExactlyOne,
                    ChildCardinality = CardinalityKind.ZeroOrMany
                };
                doc.LogicalRelationships.Add(rel);
                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = relId,
                    SourceNodeSymbolId = sourceSymbolId,
                    TargetNodeSymbolId = targetSymbolId,
                    StyleKind = "LdmRelation",
                    Label = rel.DisplayName,
                    SourceCardinality = "0..*",
                    TargetCardinality = "1..1"
                });
                return;
            }

            if (edgeToolKind is "BpmFlow" or "BpmResourceFlow" or "BpmExtendedDependency")
            {
                var (flowKind, flowLabel) = edgeToolKind switch
                {
                    "BpmResourceFlow" => (BpmFlowKind.Resource, "读写资源"),
                    "BpmExtendedDependency" => (BpmFlowKind.ExtendedDependency, "扩展依赖"),
                    _ => (BpmFlowKind.Sequence, "流转")
                };
                BpmFlow flow = new()
                {
                    Id = relId,
                    Label = flowLabel,
                    SourceNodeId = srcNode.ModelObjectId,
                    TargetNodeId = tgtNode.ModelObjectId,
                    Kind = flowKind,
                    OwnerId = diag.BpmOwnerId,
                    EventParentId = srcNode.Kind == DiagramSymbolKind.BpmBoundaryEvent
                        ? diag.NodeSymbols.FirstOrDefault(s => s.Id == srcNode.ParentSymbolId)?.ModelObjectId : null
                };
                doc.BpmFlows.Add(flow);
                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = relId,
                    SourceNodeSymbolId = sourceSymbolId,
                    TargetNodeSymbolId = targetSymbolId,
                    StyleKind = edgeToolKind,
                    Label = flow.Label
                });
                return;
            }

            if (useCaseKind.HasValue || edgeToolKind.StartsWith("Uml", StringComparison.Ordinal) && diag.Kind == DiagramKind.UmlClass)
            {
                OomRelationKind oomKind = useCaseKind ?? edgeToolKind switch
                {
                    "UmlInheritance" => OomRelationKind.Inheritance,
                    "UmlRealization" => OomRelationKind.Realization,
                    "UmlComposition" => OomRelationKind.Composition,
                    "UmlAggregation" => OomRelationKind.Aggregation,
                    "UmlDependency" => OomRelationKind.Dependency,
                    _ => OomRelationKind.Association
                };
                OomRelationship rel = new()
                {
                    Id = relId,
                    Name = oomKind.ToString().ToLowerInvariant(),
                    PackageId = diag.PackageId,
                    SourceClassifierId = srcNode.ModelObjectId,
                    TargetClassifierId = tgtNode.ModelObjectId,
                    Kind = oomKind
                };
                doc.OomRelationships.Add(rel);
                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = relId,
                    SourceNodeSymbolId = sourceSymbolId,
                    TargetNodeSymbolId = targetSymbolId,
                    StyleKind = $"Uml{oomKind}",
                    Label = oomKind switch { OomRelationKind.Include => "«include»", OomRelationKind.Extend => "«extend»", _ => rel.Name }
                });
                return;
            }

            if (diag.Kind == DiagramKind.EnterpriseArchitecture)
            {
                EamLink link = new()
                {
                    Id = relId,
                    Name = "支撑",
                    LinkType = "Supports",
                    SourceNodeId = srcNode.ModelObjectId,
                    TargetNodeId = tgtNode.ModelObjectId
                };
                doc.EamLinks.Add(link);
                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = relId,
                    SourceNodeSymbolId = sourceSymbolId,
                    TargetNodeSymbolId = targetSymbolId,
                    StyleKind = "EamLink",
                    Label = link.Name
                });
                return;
            }

            if (diag.Kind == DiagramKind.ProjectDependency)
            {
                ProjectDependencyLink dep = new()
                {
                    Id = relId,
                    SourceDocumentId = srcNode.ModelObjectId,
                    TargetDocumentId = tgtNode.ModelObjectId,
                    DependencyType = "模型依赖"
                };
                doc.ProjectDependencies.Add(dep);
                diag.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = relId,
                    SourceNodeSymbolId = sourceSymbolId,
                    TargetNodeSymbolId = targetSymbolId,
                    StyleKind = "ProjectDependency",
                    Label = dep.DependencyType
                });
                return;
            }

            // UML 扩展图（用例/时序/状态）与 XSM 图的直接连线
            string label = diag.Kind switch
            {
                DiagramKind.UmlSequence => "call()",
                DiagramKind.UmlStatechart => "trigger",
                DiagramKind.UmlUseCase => "uses",
                _ => "ref"
            };
            diag.EdgeSymbols.Add(new DiagramEdgeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelRelationId = relId,
                SourceNodeSymbolId = sourceSymbolId,
                TargetNodeSymbolId = targetSymbolId,
                StyleKind = edgeToolKind,
                Label = label
            });
        });

        return relId;
    }

    /// <summary>
    /// 使用剪刀工具或 Delete 键删除图纸上选中的任意符号、批注或连线。
    /// </summary>
    /// <param name="diagramId">图纸稳定标识。</param>
    /// <param name="targetId">待删除的符号、批注或连线标识。</param>
    public void DeleteSymbolOrElementByTool(string diagramId, string targetId, bool deleteSharedNotes = false)
    {
        if (string.IsNullOrWhiteSpace(targetId))
        {
            return;
        }

        Diagram? diag = Document.FindDiagram(diagramId);
        if (diag is null)
        {
            return;
        }

        if (diag.Annotations.Any(a => string.Equals(a.Id, targetId, StringComparison.Ordinal)))
        {
            DeleteAnnotation(diagramId, targetId);
            return;
        }

        if (diag.NoteLinks.Any(l => string.Equals(l.Id, targetId, StringComparison.Ordinal)))
        {
            ExecuteEdit("删除批注连线", d =>
            {
                d.FindDiagram(diagramId)?.NoteLinks.RemoveAll(l => string.Equals(l.Id, targetId, StringComparison.Ordinal));
            });
            return;
        }

        TableSymbol? tableSym = diag.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, targetId, StringComparison.Ordinal));
        if (tableSym is not null)
        {
            ExecuteEdit("从图纸移除表符号", d =>
            {
                Diagram? targetDiag = d.FindDiagram(diagramId);
                if (targetDiag is null)
                {
                    return;
                }

                RemoveConnectionNotes(targetDiag, AttachedConnections(targetDiag, targetId), deleteSharedNotes);
                targetDiag.TableSymbols.RemoveAll(s => string.Equals(s.Id, targetId, StringComparison.Ordinal));
                targetDiag.ForeignKeySymbols.RemoveAll(e =>
                    string.Equals(e.SourceTableSymbolId, targetId, StringComparison.Ordinal)
                    || string.Equals(e.TargetTableSymbolId, targetId, StringComparison.Ordinal));
                targetDiag.NoteLinks.RemoveAll(l =>
                    string.Equals(l.SourceId, targetId, StringComparison.Ordinal)
                    || string.Equals(l.TargetId, targetId, StringComparison.Ordinal));
            });
            return;
        }

        DiagramNodeSymbol? nodeSym = diag.NodeSymbols.FirstOrDefault(s => string.Equals(s.Id, targetId, StringComparison.Ordinal));
        if (nodeSym is not null)
        {
            ExecuteEdit("从图纸移除节点符号", d =>
            {
                Diagram? targetDiag = d.FindDiagram(diagramId);
                if (targetDiag is null)
                {
                    return;
                }

                RemoveConnectionNotes(targetDiag, AttachedConnections(targetDiag, targetId), deleteSharedNotes);
                if (targetDiag.Kind == DiagramKind.BusinessProcess)
                {
                    RemoveBpmDiagramSymbols(targetDiag, targetId);
                    return;
                }

                // 若删除的是 ISA 继承枢纽，同步移除底层概念/逻辑继承对象与关联连线，防止转 PDM 残留幽灵继承
                if (nodeSym.Kind == DiagramSymbolKind.InheritanceHub)
                {
                    string inhId = nodeSym.ModelObjectId;
                    d.ConceptualInheritances.RemoveAll(i => string.Equals(i.Id, inhId, StringComparison.Ordinal));
                    d.LogicalInheritances.RemoveAll(i => string.Equals(i.Id, inhId, StringComparison.Ordinal));
                    targetDiag.EdgeSymbols.RemoveAll(e => string.Equals(e.ModelRelationId, inhId, StringComparison.Ordinal));
                }

                targetDiag.NodeSymbols.RemoveAll(s => string.Equals(s.Id, targetId, StringComparison.Ordinal));
                targetDiag.EdgeSymbols.RemoveAll(e =>
                    string.Equals(e.SourceNodeSymbolId, targetId, StringComparison.Ordinal)
                    || string.Equals(e.TargetNodeSymbolId, targetId, StringComparison.Ordinal));
                targetDiag.NoteLinks.RemoveAll(l =>
                    string.Equals(l.SourceId, targetId, StringComparison.Ordinal)
                    || string.Equals(l.TargetId, targetId, StringComparison.Ordinal));

                // 若移除的是实体图元，清理该图纸上已失去父实体箭头或无剩余子类连线的孤立 ISA 枢纽符号
                List<string> orphanHubIds = targetDiag.NodeSymbols
                    .Where(n => n.Kind == DiagramSymbolKind.InheritanceHub &&
                        (!targetDiag.EdgeSymbols.Any(e => string.Equals(e.SourceNodeSymbolId, n.Id, StringComparison.Ordinal) && e.StyleKind == "Inheritance")
                         || !targetDiag.EdgeSymbols.Any(e => string.Equals(e.TargetNodeSymbolId, n.Id, StringComparison.Ordinal) && e.StyleKind == "InheritanceLink")))
                    .Select(n => n.Id)
                    .ToList();
                if (orphanHubIds.Count > 0)
                {
                    targetDiag.NodeSymbols.RemoveAll(n => orphanHubIds.Contains(n.Id));
                    targetDiag.EdgeSymbols.RemoveAll(e =>
                        orphanHubIds.Contains(e.SourceNodeSymbolId) || orphanHubIds.Contains(e.TargetNodeSymbolId));
                }
            });
            return;
        }

        ForeignKeySymbol? fkSym = diag.ForeignKeySymbols.FirstOrDefault(e =>
            string.Equals(e.Id, targetId, StringComparison.Ordinal)
            || string.Equals(e.ForeignKeyId, targetId, StringComparison.Ordinal));
        if (fkSym is not null)
        {
            DeleteForeignKey(fkSym.ForeignKeyId, deleteSharedNotes);
            return;
        }

        // 同时按连线图符 Id 与底层 ModelRelationId 匹配（画布点选/Delete 键传入的是 ModelRelationId）
        DiagramEdgeSymbol? edgeSym = diag.EdgeSymbols.FirstOrDefault(e =>
            string.Equals(e.Id, targetId, StringComparison.Ordinal)
            || string.Equals(e.ModelRelationId, targetId, StringComparison.Ordinal));
        if (edgeSym is not null)
        {
            ExecuteEdit("删除关系与连线", d =>
            {
                Diagram current = d.FindDiagram(diagramId)!;
                if (current.Kind == DiagramKind.BusinessProcess)
                {
                    RemoveConnectionNotes(current, [edgeSym.Id], deleteSharedNotes);
                    RemoveBpmDiagramSymbols(current, edgeSym.Id);
                    return;
                }

                string relId = edgeSym.ModelRelationId;
                if (edgeSym.StyleKind == "InheritanceLink" && string.Equals(edgeSym.Id, targetId, StringComparison.Ordinal))
                {
                    // 仅移除单个子类分支；若该继承已无剩余子类则整条继承一并清理
                    DiagramNodeSymbol? childNode = current.NodeSymbols.FirstOrDefault(n => string.Equals(n.Id, edgeSym.SourceNodeSymbolId, StringComparison.Ordinal));
                    if (childNode is null) return;
                    var conceptual = d.ConceptualInheritances.FirstOrDefault(i => i.Id == relId);
                    var logical = d.LogicalInheritances.FirstOrDefault(i => i.Id == relId);
                    var children = conceptual?.ChildEntityIds ?? logical?.ChildEntityIds;
                    children?.RemoveAll(id => id == childNode.ModelObjectId);
                    if (children?.Count == 0)
                    {
                        if (conceptual is not null) d.ConceptualInheritances.Remove(conceptual);
                        if (logical is not null) d.LogicalInheritances.Remove(logical);
                    }
                    RemoveRelationSymbols(d, relId, deleteSharedNotes, children?.Count == 0 ? null : childNode.ModelObjectId);
                    return;
                }

                // 同步清理底层领域关系对象与图纸连线
                d.ConceptualRelationships.RemoveAll(r => string.Equals(r.Id, relId, StringComparison.Ordinal));
                d.LogicalRelationships.RemoveAll(r => string.Equals(r.Id, relId, StringComparison.Ordinal));
                d.OomRelationships.RemoveAll(r => string.Equals(r.Id, relId, StringComparison.Ordinal));
                d.BpmFlows.RemoveAll(r => string.Equals(r.Id, relId, StringComparison.Ordinal));
                d.ConceptualInheritances.RemoveAll(i => i.Id == relId);
                d.LogicalInheritances.RemoveAll(i => i.Id == relId);
                if (string.IsNullOrEmpty(relId))
                {
                    current.EdgeSymbols.RemoveAll(e => e.Id == edgeSym.Id);
                    RemoveConnectionNotes(current, [edgeSym.Id], deleteSharedNotes);
                }
                else RemoveRelationSymbols(d, relId, deleteSharedNotes);
            });
        }
    }

    /// <summary>
    /// 在当前图纸上原地克隆指定物理表、概念实体、逻辑实体、UML 类或 BPM 节点（对应 Ctrl+C / Ctrl+V / Ctrl+D 快捷复制）。
    /// </summary>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="symbolId">源图元符号标识。</param>
    /// <returns>克隆生成的新图元符号标识；不支持克隆时返回 <c>null</c>。</returns>
    public string? DuplicateSymbolOnDiagram(string diagramId, string symbolId)
    {
        if (string.IsNullOrWhiteSpace(diagramId) || string.IsNullOrWhiteSpace(symbolId)) return null;
        Diagram? preview = Document.FindDiagram(diagramId);
        if (preview is null) return null;

        string? createdSymbolId = null;

        // 1. 克隆 PDM 物理表
        TableSymbol? tblSym = preview.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
        if (tblSym is not null && Document.FindTable(tblSym.TableId) is not null)
        {
            ExecuteEdit("克隆物理表副本", doc =>
            {
                Diagram? diag = doc.FindDiagram(diagramId);
                Table? src = doc.FindTable(tblSym.TableId);
                if (diag is null || src is null) return;

                Table copy = src.Clone();
                copy.Id = Guid.NewGuid().ToString("N");
                copy.SourceObjectId = null;
                int seq = 1;
                string baseCode = $"{src.Code}_Copy";
                string candidateCode = baseCode;
                while (doc.Tables.Any(t => string.Equals(t.Code, candidateCode, StringComparison.OrdinalIgnoreCase)))
                {
                    candidateCode = $"{baseCode}{++seq}";
                }
                copy.Code = candidateCode;
                copy.DisplayName = $"{src.DisplayName}_副本{(seq > 1 ? seq.ToString() : string.Empty)}";

                // 为克隆表重新生成列、键、索引稳定 ID 并映射关系
                Dictionary<string, string> colMap = new(StringComparer.Ordinal);
                foreach (Column c in copy.Columns)
                {
                    string oldId = c.Id;
                    c.Id = Guid.NewGuid().ToString("N");
                    c.SourceObjectId = null;
                    colMap[oldId] = c.Id;
                }
                foreach (TableKey k in copy.Keys)
                {
                    k.Id = Guid.NewGuid().ToString("N");
                    k.Name = k.IsPrimary ? $"PK_{copy.Code}" : $"{k.Name}_Copy";
                    k.ColumnIds = k.ColumnIds.Where(colMap.ContainsKey).Select(id => colMap[id]).ToList();
                }
                foreach (TableIndex idx in copy.Indexes)
                {
                    idx.Id = Guid.NewGuid().ToString("N");
                    idx.Name = $"{idx.Name}_Copy";
                    foreach (IndexColumn ic in idx.Columns)
                    {
                        if (colMap.TryGetValue(ic.ColumnId, out string? mapped)) ic.ColumnId = mapped;
                    }
                }

                doc.Tables.Add(copy);
                string newSymId = Guid.NewGuid().ToString("N");
                diag.TableSymbols.Add(new TableSymbol
                {
                    Id = newSymId,
                    TableId = copy.Id,
                    X = tblSym.X + 44,
                    Y = tblSym.Y + 44,
                    Width = tblSym.Width,
                    Height = tblSym.Height,
                    AccentColor = tblSym.AccentColor
                });
                createdSymbolId = newSymId;
            });
            return createdSymbolId;
        }

        // 2. 克隆 CDM 概念实体 / LDM 逻辑实体 / OOM 分类器 / BPM 节点
        DiagramNodeSymbol? nodeSym = preview.NodeSymbols.FirstOrDefault(n => string.Equals(n.Id, symbolId, StringComparison.Ordinal));
        if (nodeSym is null) return null;

        if (nodeSym.Kind == DiagramSymbolKind.ConceptualEntity && Document.FindConceptualEntity(nodeSym.ModelObjectId) is not null)
        {
            ExecuteEdit("克隆概念实体副本", doc =>
            {
                Diagram? diag = doc.FindDiagram(diagramId);
                ConceptualEntity? src = doc.FindConceptualEntity(nodeSym.ModelObjectId);
                if (diag is null || src is null) return;

                ConceptualEntity copy = src.Clone();
                copy.Id = Guid.NewGuid().ToString("N");
                int seq = 1;
                string candidateCode = $"{src.Code}_Copy";
                while (doc.ConceptualEntities.Any(e => string.Equals(e.Code, candidateCode, StringComparison.OrdinalIgnoreCase)))
                {
                    candidateCode = $"{src.Code}_Copy{++seq}";
                }
                copy.Code = candidateCode;
                copy.DisplayName = $"{src.DisplayName}_副本{(seq > 1 ? seq.ToString() : string.Empty)}";
                doc.ConceptualEntities.Add(copy);

                string newSymId = Guid.NewGuid().ToString("N");
                diag.NodeSymbols.Add(new DiagramNodeSymbol
                {
                    Id = newSymId,
                    ModelObjectId = copy.Id,
                    Kind = nodeSym.Kind,
                    X = nodeSym.X + 44,
                    Y = nodeSym.Y + 44,
                    Width = nodeSym.Width,
                    Height = nodeSym.Height,
                    AccentColor = nodeSym.AccentColor
                });
                createdSymbolId = newSymId;
            });
            return createdSymbolId;
        }

        if (nodeSym.Kind == DiagramSymbolKind.LogicalEntity && Document.FindLogicalEntity(nodeSym.ModelObjectId) is not null)
        {
            ExecuteEdit("克隆逻辑实体副本", doc =>
            {
                Diagram? diag = doc.FindDiagram(diagramId);
                LogicalEntity? src = doc.FindLogicalEntity(nodeSym.ModelObjectId);
                if (diag is null || src is null) return;

                LogicalEntity copy = src.Clone();
                copy.Id = Guid.NewGuid().ToString("N");
                copy.SourceObjectId = null;
                int seq = 1;
                string candidateCode = $"{src.Code}_Copy";
                while (doc.LogicalEntities.Any(e => string.Equals(e.Code, candidateCode, StringComparison.OrdinalIgnoreCase)))
                {
                    candidateCode = $"{src.Code}_Copy{++seq}";
                }
                copy.Code = candidateCode;
                copy.DisplayName = $"{src.DisplayName}_副本{(seq > 1 ? seq.ToString() : string.Empty)}";
                doc.LogicalEntities.Add(copy);

                string newSymId = Guid.NewGuid().ToString("N");
                diag.NodeSymbols.Add(new DiagramNodeSymbol
                {
                    Id = newSymId,
                    ModelObjectId = copy.Id,
                    Kind = nodeSym.Kind,
                    X = nodeSym.X + 44,
                    Y = nodeSym.Y + 44,
                    Width = nodeSym.Width,
                    Height = nodeSym.Height,
                    AccentColor = nodeSym.AccentColor
                });
                createdSymbolId = newSymId;
            });
            return createdSymbolId;
        }

        return null;
    }

    /// <summary>
    /// 放置预定义符号模板：标准企业审计物理表（自带主键、业务编码、名称、创建时间、更新时间、逻辑删除标记）。
    /// </summary>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>新建审计表的稳定标识。</returns>
    public string AddPredefinedAuditTable(string diagramId, double x, double y)
    {
        string tableId = Guid.NewGuid().ToString("N");
        string pkId = Guid.NewGuid().ToString("N");
        string schema = Document.Schemas.FirstOrDefault() ?? "dbo";
        int seq = Document.Tables.Count + 1;
        string code = $"AuditEntity_{seq}";

        ExecuteEdit($"放置预定义审计表 {code}", doc =>
        {
            Table table = new()
            {
                Id = tableId,
                Schema = schema,
                DisplayName = $"标准审计表 {seq}",
                Code = code,
                Comment = "由预定义符号模板生成的标准审计字段表",
                Columns =
                [
                    new Column { Id = pkId, DisplayName = "主键编号", Code = "Id", LogicalType = LogicalDataType.BigInteger, IsNullable = false, IsIdentity = true },
                    new Column { Id = Guid.NewGuid().ToString("N"), DisplayName = "业务编码", Code = "BizCode", LogicalType = LogicalDataType.VarChar, Length = 64, IsNullable = false },
                    new Column { Id = Guid.NewGuid().ToString("N"), DisplayName = "名称", Code = "Name", LogicalType = LogicalDataType.NVarChar, Length = 120, IsNullable = false },
                    new Column { Id = Guid.NewGuid().ToString("N"), DisplayName = "创建时间", Code = "CreatedAt", LogicalType = LogicalDataType.DateTime, IsNullable = false },
                    new Column { Id = Guid.NewGuid().ToString("N"), DisplayName = "更新时间", Code = "UpdatedAt", LogicalType = LogicalDataType.DateTime, IsNullable = true },
                    new Column { Id = Guid.NewGuid().ToString("N"), DisplayName = "软删除标记", Code = "IsDeleted", LogicalType = LogicalDataType.Boolean, IsNullable = false, DefaultValue = "0" }
                ],
                Keys =
                [
                    new TableKey { Id = Guid.NewGuid().ToString("N"), Name = $"PK_{code}", IsPrimary = true, ColumnIds = [pkId] }
                ]
            };

            doc.Tables.Add(table);
            Diagram? diag = doc.FindDiagram(diagramId) ?? doc.Diagrams.FirstOrDefault();
            diag?.TableSymbols.Add(new TableSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                TableId = tableId,
                X = Math.Round(x, 1),
                Y = Math.Round(y, 1),
                Width = 256,
                Height = 200,
                AccentColor = "#13C2C2"
            });
        });

        return tableId;
    }

    /// <summary>
    /// 在 UML 用例图、时序图或状态图上放置扩展图元节点（参与者、用例、生命线、初始态、状态、终态）。
    /// </summary>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="symbolKind">UML 扩展节点图元类别。</param>
    /// <param name="name">节点名称。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>新建节点符号稳定标识。</returns>
    public string AddUmlExtendedNode(string diagramId, DiagramSymbolKind symbolKind, string name, double x, double y)
    {
        string objId = Guid.NewGuid().ToString("N");
        string symId = Guid.NewGuid().ToString("N");
        (double w, double h, string accent) = symbolKind switch
        {
            DiagramSymbolKind.UmlActor => (86d, 110d, "#2F54EB"),
            DiagramSymbolKind.UmlUseCase => (168d, 72d, "#1677FF"),
            DiagramSymbolKind.UmlLifeline => (148d, 260d, "#722ED1"),
            DiagramSymbolKind.UmlInitialState => (36d, 36d, "#262626"),
            DiagramSymbolKind.UmlFinalState => (42d, 42d, "#FF4D4F"),
            _ => (164d, 72d, "#13C2C2")
        };

        ExecuteEdit($"添加 UML 扩展图元 {name}", doc =>
        {
            Diagram? diag = doc.FindDiagram(diagramId) ?? doc.Diagrams.FirstOrDefault();
            // 用 OomClassifier 承载扩展 UML 图元的元数据以统一对象浏览器与属性编辑
            doc.OomClassifiers.Add(new OomClassifier
            {
                Id = objId,
                Name = name,
                DisplayName = name,
                Namespace = "UML.Behavior",
                Kind = symbolKind switch { DiagramSymbolKind.UmlActor => OomClassifierKind.Actor, DiagramSymbolKind.UmlUseCase => OomClassifierKind.UseCase,
                    _ => OomClassifierKind.Class },
                PackageId = diag?.PackageId,
                Comment = $"UML 扩展图元 ({symbolKind})"
            });

            diag?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = symId,
                ModelObjectId = objId,
                Kind = symbolKind,
                X = Math.Round(x, 1),
                Y = Math.Round(y, 1),
                Width = w,
                Height = h,
                AccentColor = accent
            });
        });

        return symId;
    }

    /// <summary>
    /// 新增 XML Schema（XSM）节点并在 XSM 图纸上放置图形符号。
    /// </summary>
    /// <param name="name">元素或类型名。</param>
    /// <param name="kind">XSM 节点类别。</param>
    /// <param name="dataType">XSD 类型。</param>
    /// <param name="parentId">可选父节点标识。</param>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>新建 XSM 节点稳定标识。</returns>
    public string AddXsmItem(
        string name,
        XsmNodeKind kind,
        string dataType,
        string? parentId,
        string? diagramId,
        double x,
        double y)
    {
        string id = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新建 XSM 节点 {name}", doc =>
        {
            doc.XsmItems.Add(new XsmItem
            {
                Id = id,
                Name = name,
                Kind = kind,
                DataType = string.IsNullOrWhiteSpace(dataType) ? "xs:string" : dataType,
                ParentId = parentId
            });

            Diagram? diag = ResolveTypedDiagram(doc, diagramId, DiagramKind.XmlSchema, "XSM · XML Schema 模式图");
            diag?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = id,
                Kind = kind == XsmNodeKind.ComplexType ? DiagramSymbolKind.XsmComplexType : DiagramSymbolKind.XsmElement,
                X = Math.Round(x, 1),
                Y = Math.Round(y, 1),
                Width = 216,
                Height = 84,
                AccentColor = kind == XsmNodeKind.ComplexType ? "#722ED1" : "#1677FF"
            });
        });

        return id;
    }

    /// <summary>
    /// 删除指定 XSM 节点及其图纸符号。
    /// </summary>
    /// <param name="itemId">XSM 节点稳定标识。</param>
    public void DeleteXsmItem(string itemId)
    {
        ExecuteEdit("删除 XSM 节点", doc =>
        {
            doc.XsmItems.RemoveAll(i => string.Equals(i.Id, itemId, StringComparison.Ordinal));
            RemoveNodeSymbolsForModelObject(doc, itemId);
        });
    }

    /// <summary>
    /// 向需求管理矩阵（RQM）新增一条可追溯需求条目。
    /// </summary>
    /// <param name="code">需求编号。</param>
    /// <param name="title">需求标题。</param>
    /// <param name="description">需求说明。</param>
    /// <param name="priority">优先级。</param>
    /// <param name="status">状态。</param>
    /// <param name="owner">负责人。</param>
    /// <param name="linkedObjectId">关联模型对象稳定标识。</param>
    /// <returns>新建需求条目稳定标识。</returns>
    public string AddRequirement(
        string code,
        string title,
        string description,
        string priority,
        string status,
        string owner,
        string? linkedObjectId)
    {
        string id = Guid.NewGuid().ToString("N");
        ExecuteEdit($"新增需求 {code}", doc =>
        {
            doc.Requirements.Add(new RequirementItem
            {
                Id = id,
                Code = string.IsNullOrWhiteSpace(code) ? $"REQ-{doc.Requirements.Count + 1:D3}" : code.Trim(),
                Title = title.Trim(),
                Description = description.Trim(),
                Priority = string.IsNullOrWhiteSpace(priority) ? "高" : priority,
                Status = string.IsNullOrWhiteSpace(status) ? "已评审" : status,
                Owner = string.IsNullOrWhiteSpace(owner) ? "架构组" : owner,
                LinkedModelObjectId = linkedObjectId
            });
        });

        return id;
    }

    /// <summary>
    /// 更新需求矩阵中已有需求条目的属性与对象关联。
    /// </summary>
    /// <param name="updated">更新后的需求对象。</param>
    public void UpdateRequirement(RequirementItem updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        ExecuteEdit($"更新需求 {updated.Code}", doc =>
        {
            int idx = doc.Requirements.FindIndex(r => string.Equals(r.Id, updated.Id, StringComparison.Ordinal));
            if (idx >= 0)
            {
                doc.Requirements[idx] = updated.Clone();
            }
        });
    }

    /// <summary>
    /// 删除需求矩阵中的指定条目。
    /// </summary>
    /// <param name="requirementId">待删除需求稳定标识。</param>
    public void DeleteRequirement(string requirementId)
    {
        ExecuteEdit("删除需求条目", doc =>
        {
            var removed = new HashSet<string>(StringComparer.Ordinal) { requirementId };
            var children = doc.Requirements.ToLookup(r => r.ParentId, r => r.Id);
            var pending = new Queue<string>();
            pending.Enqueue(requirementId);
            while (pending.TryDequeue(out var id))
                foreach (var child in children[id])
                    if (removed.Add(child)) pending.Enqueue(child);
            doc.Requirements.RemoveAll(r => removed.Contains(r.Id));
            doc.RequirementTraceLinks.RemoveAll(l => removed.Contains(l.SourceId) || removed.Contains(l.TargetId));
        });
    }

    /// <summary>
    /// 新增企业架构模型（EAM）节点并在 EAM 图纸上放置分层符号。
    /// </summary>
    /// <param name="name">架构节点名称。</param>
    /// <param name="code">编码。</param>
    /// <param name="layer">所属企业架构分层。</param>
    /// <param name="stereotype">构造型标签。</param>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="x">水平坐标。</param>
    /// <param name="y">垂直坐标。</param>
    /// <returns>新建架构节点稳定标识。</returns>
    public string AddEamNode(
        string name,
        string code,
        EamLayerKind layer,
        string stereotype,
        string? diagramId,
        double x,
        double y)
    {
        string id = Guid.NewGuid().ToString("N");
        string accent = layer switch
        {
            EamLayerKind.Business => "#FA8C16",
            EamLayerKind.Data => "#13C2C2",
            EamLayerKind.Technology => "#52C41A",
            _ => "#1677FF"
        };

        ExecuteEdit($"新建 EAM 架构节点 {name}", doc =>
        {
            doc.EamNodes.Add(new EamNode
            {
                Id = id,
                Name = name,
                Code = code,
                Layer = layer,
                Stereotype = string.IsNullOrWhiteSpace(stereotype) ? layer.ToString() : stereotype
            });

            Diagram? diag = ResolveTypedDiagram(doc, diagramId, DiagramKind.EnterpriseArchitecture, "EAM · 企业架构蓝图");
            diag?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = id,
                Kind = DiagramSymbolKind.EamNode,
                X = Math.Round(x, 1),
                Y = Math.Round(y, 1),
                Width = 224,
                Height = 92,
                AccentColor = accent
            });
        });

        return id;
    }

    /// <summary>
    /// 保存或更新自定义 DBMS 配置模板（对应 .xdb 规范）。
    /// </summary>
    /// <param name="profile">DBMS 配置对象。</param>
    public void SaveDbmsProfile(DbmsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ExecuteEdit($"保存 DBMS 配置 {profile.Name}", doc =>
        {
            int idx = doc.DbmsProfiles.FindIndex(p => string.Equals(p.Id, profile.Id, StringComparison.Ordinal));
            if (idx >= 0)
            {
                doc.DbmsProfiles[idx] = profile.Clone();
            }
            else
            {
                doc.DbmsProfiles.Add(profile.Clone());
            }
        });
    }

    /// <summary>
    /// 将新签入的仓库版本快照写入模型文档的版本历史集合。
    /// </summary>
    /// <param name="snapshot">版本快照记录。</param>
    public void AddRevisionSnapshot(ModelRevisionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ExecuteEdit($"签入仓库版本 {snapshot.VersionLabel}", doc =>
        {
            ModelRevisionSnapshot copy = snapshot.Clone();
            if (string.IsNullOrWhiteSpace(copy.BranchName))
            {
                copy.BranchName = doc.ActiveBranch;
            }

            doc.Revisions.Insert(0, copy);
        });
    }

    /// <summary>
    /// 更新外键连线的手工折点。首次加点时将当前可见端点与折点一起提交，支持单步撤销。
    /// </summary>
    /// <param name="diagramId">图纸稳定标识。</param>
    /// <param name="fkSymbolId">外键连线符号稳定标识。</param>
    /// <param name="bendPoints">新的中间转折点序列。</param>
    public void UpdateForeignKeyBendPoints(string diagramId, string fkSymbolId, IReadOnlyList<DiagramPoint> bendPoints)
    {
        ExecuteEdit("调整外键连线转折点", doc =>
        {
            Diagram? diag = doc.FindDiagram(diagramId);
            ForeignKeySymbol? sym = diag?.ForeignKeySymbols.FirstOrDefault(s =>
                string.Equals(s.Id, fkSymbolId, StringComparison.Ordinal)
                || string.Equals(s.ForeignKeyId, fkSymbolId, StringComparison.Ordinal));
            if (diag is not null && sym is not null)
            {
                if (sym.BendPoints.Count == 0 && bendPoints.Count > 0 && diag.DisplayPreferences.LineRoutingStyle != "Direct")
                    PinVisibleEndpoints(doc, diag, sym);
                sym.BendPoints = bendPoints.Select(p => p.Clone()).ToList();
            }
        });
    }

    /// <summary>自动路径转手工折线时固定两端，避免第一次拖动中点就跳回文件中已失效的旧边。</summary>
    /// <param name="doc">当前编辑副本，用于获取决定表显示高度的列数。</param>
    /// <param name="diagram">外键所在图纸，决定平行关系的显示顺序。</param>
    /// <param name="edge">将要添加折点的外键图符，缺少任一端表图符时保留原锚点。</param>
    private static void PinVisibleEndpoints(ModelDocument doc, Diagram diagram, ForeignKeySymbol edge)
    {
        var source = diagram.TableSymbols.FirstOrDefault(s => s.Id == edge.SourceTableSymbolId);
        var target = diagram.TableSymbols.FirstOrDefault(s => s.Id == edge.TargetTableSymbolId);
        if (source is null || target is null) return;

        int sourceColumns = doc.FindTable(source.TableId)?.Columns.Count ?? 0;
        int targetColumns = doc.FindTable(target.TableId)?.Columns.Count ?? 0;
        var a = TableSymbol.DisplaySize(source.Width, source.Height, sourceColumns);
        var b = TableSymbol.DisplaySize(target.Width, target.Height, targetColumns);
        var from = (source.X, source.Y, a.Width, a.Height);
        var to = (target.X, target.Y, b.Width, b.Height);
        // 以和画布相同的可见高度避开第三张表，保证首次新增折点固定的是绕行后的端点。
        var entities = ErObstacles.FromDiagram(diagram, table =>
        {
            var size = TableSymbol.DisplaySize(table.Width, table.Height, doc.FindTable(table.TableId)?.Columns.Count ?? 0);
            return (table.X, table.Y, size.Width, size.Height);
        });
        var route = ErRelationshipPath.Visible(from, to, source.Id == target.Id, false, [],
            source.DisplayAnchor(edge.SourceAnchor, sourceColumns), target.DisplayAnchor(edge.TargetAnchor, targetColumns),
            ErRelationshipPath.ParallelLanes(diagram).GetValueOrDefault(edge.Id), entities: entities);

        // 显示时表可能被撑大。写回原生尺寸下的相对位置，防止下次投影时重复放大。
        edge.SourceAnchor = ManualRelationshipPath.Reframe(route[0], from, (source.X, source.Y, source.Width, source.Height));
        edge.TargetAnchor = ManualRelationshipPath.Reframe(route[^1], to, (target.X, target.Y, target.Width, target.Height));
    }

    /// <summary>
    /// 更新指定图纸的显示偏好（Display Preferences：类型/可空性/Name-Code/分页线/鹰眼/路由风格）。
    /// </summary>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="preferences">新显示偏好对象。</param>
    public void UpdateDiagramDisplayPreferences(string diagramId, DiagramDisplayPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ExecuteEdit("更新图纸显示偏好", doc =>
        {
            Diagram? diag = doc.FindDiagram(diagramId);
            if (diag is not null)
            {
                diag.DisplayPreferences = preferences.Clone();
            }
        });
    }

    /// <summary>
    /// 将指定页面设置批量应用到文档内的全部图纸（Batch Page Setup）。
    /// </summary>
    /// <param name="pageSetup">要批量套用的纸张、方向与页边距配置。</param>
    public void ApplyPageSetupToAllDiagrams(DiagramPageSetup pageSetup)
    {
        ArgumentNullException.ThrowIfNull(pageSetup);
        ExecuteEdit("批量应用页面设置到全部图纸", doc =>
        {
            foreach (Diagram diag in doc.Diagrams)
            {
                diag.PageSetup = pageSetup;
            }
        });
    }

    /// <summary>
    /// 在画布内联重命名任意物理表、通用节点或自由批注标题。
    /// </summary>
    /// <param name="diagramId">图纸标识。</param>
    /// <param name="symbolId">符号或批注稳定标识。</param>
    /// <param name="newName">新名称。</param>
    public void RenameSymbolInline(string diagramId, string symbolId, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
        {
            return;
        }

        string trimmed = newName.Trim();
        ExecuteEdit($"内联重命名 → {trimmed}", doc =>
        {
            Diagram? diag = doc.FindDiagram(diagramId);
            if (diag is null) return;

            TableSymbol? tSym = diag.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
            if (tSym is not null)
            {
                Table? tbl = doc.FindTable(tSym.TableId);
                if (tbl is not null) tbl.DisplayName = trimmed;
                return;
            }

            DiagramAnnotation? ann = diag.Annotations.FirstOrDefault(a => string.Equals(a.Id, symbolId, StringComparison.Ordinal));
            if (ann is not null)
            {
                ann.Title = trimmed;
                return;
            }

            DiagramNodeSymbol? nSym = diag.NodeSymbols.FirstOrDefault(n => string.Equals(n.Id, symbolId, StringComparison.Ordinal));
            if (nSym is null) return;

            if (doc.FindConceptualEntity(nSym.ModelObjectId) is { } cdm) cdm.DisplayName = trimmed;
            else if (doc.FindLogicalEntity(nSym.ModelObjectId) is { } ldm) ldm.DisplayName = trimmed;
            else if (doc.FindBpmNode(nSym.ModelObjectId) is { } bpm) bpm.Name = trimmed;
            else if (doc.FindOomClassifier(nSym.ModelObjectId) is { } oom) oom.Name = trimmed;
            else if (doc.EamNodes.FirstOrDefault(e => e.Id == nSym.ModelObjectId) is { } eam) eam.Name = trimmed;
            else if (doc.XsmItems.FirstOrDefault(x => x.Id == nSym.ModelObjectId) is { } xsm) xsm.Name = trimmed;
            else if (doc.DmmNodes.FirstOrDefault(d => d.Id == nSym.ModelObjectId) is { } dmm) dmm.Name = trimmed;
        });
    }

    /// <summary>新增物理数据库序列（Sequence）。</summary>
    /// <param name="sequence">序列对象。</param>
    public void AddSequence(DatabaseSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        ExecuteEdit($"新建序列 {sequence.Name}", doc => doc.Sequences.Add(sequence.Clone()));
    }

    /// <summary>删除指定物理数据库序列。</summary>
    /// <param name="sequenceId">序列标识。</param>
    public void DeleteSequence(string sequenceId)
    {
        ExecuteEdit("删除序列", doc => doc.Sequences.RemoveAll(s => string.Equals(s.Id, sequenceId, StringComparison.Ordinal)));
    }

    /// <summary>向指定物理表新增检查约束（CHECK Constraint）。</summary>
    /// <param name="tableId">物理表稳定标识。</param>
    /// <param name="constraint">检查约束对象。</param>
    public void AddCheckConstraint(string tableId, CheckConstraint constraint)
    {
        ArgumentNullException.ThrowIfNull(constraint);
        ExecuteEdit($"添加检查约束 {constraint.Name}", doc => doc.FindTable(tableId)?.CheckConstraints.Add(constraint.Clone()));
    }

    /// <summary>更新指定物理表的包路径（PackageName）与表空间。</summary>
    /// <param name="tableId">物理表标识。</param>
    /// <param name="packageName">所属包名。</param>
    /// <param name="tablespace">表空间名称。</param>
    public void UpdateTablePhysicalOptions(string tableId, string? packageName, string? tablespace)
    {
        ExecuteEdit("更新表包路径与表空间", doc =>
        {
            Table? tbl = doc.FindTable(tableId);
            if (tbl is not null)
            {
                tbl.AssignPackagePath(packageName);
                tbl.Tablespace = string.IsNullOrWhiteSpace(tablespace) ? null : tablespace.Trim();
            }
        });
    }

    /// <summary>向业务词汇表（GLM）新增标准术语。</summary>
    /// <param name="term">词汇表术语对象。</param>
    public void AddGlossaryTerm(GlossaryTerm term)
    {
        ArgumentNullException.ThrowIfNull(term);
        ExecuteEdit($"新增词汇术语 {term.Name}", doc => doc.GlossaryTerms.Add(term.Clone()));
    }

    /// <summary>删除指定词汇表术语。</summary>
    /// <param name="termId">术语标识。</param>
    public void DeleteGlossaryTerm(string termId)
    {
        ExecuteEdit("删除词汇术语", doc => doc.GlossaryTerms.RemoveAll(t => string.Equals(t.Id, termId, StringComparison.Ordinal)));
    }

    /// <summary>根据业务词汇表（GLM）将中文表名/列名一键标准化替换为规范英文物理 Code，返回受影响对象计数。</summary>
    /// <returns>成功规范化的表/列数量。</returns>
    public int ApplyGlossaryStandardization()
    {
        int standardized = 0;
        ExecuteEdit("按业务词汇表 (GLM) 标准化命名", doc =>
        {
            List<GlossaryTerm> orderedTerms = doc.GlossaryTerms
                .Where(t => !string.IsNullOrWhiteSpace(t.Name) && !string.IsNullOrWhiteSpace(t.StandardCode))
                .OrderByDescending(t => t.Name.Length)
                .ToList();

            foreach (Table table in doc.Tables)
            {
                if (TryTranslateByGlossary(table.DisplayName, orderedTerms, out string mappedTable))
                {
                    table.Code = mappedTable;
                    standardized++;
                }

                foreach (Column col in table.Columns)
                {
                    if (TryTranslateByGlossary(col.DisplayName, orderedTerms, out string mappedCol))
                    {
                        col.Code = mappedCol;
                        standardized++;
                    }
                }
            }
        });

        return standardized;
    }

    /// <summary>新增数据移动模型（DMM / ETL）节点并在 DMM 图纸上落放。</summary>
    /// <param name="name">节点名称。</param>
    /// <param name="nodeKind">节点类别（Source / Transform / Target）。</param>
    /// <param name="rule">转换规则。</param>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="x">横坐标。</param>
    /// <param name="y">纵坐标。</param>
    /// <returns>新建 DMM 节点稳定标识。</returns>
    public string AddDmmNode(string name, string nodeKind, string rule, string? diagramId, double x, double y)
    {
        string id = Guid.NewGuid().ToString("N");
        DiagramSymbolKind symKind = nodeKind switch
        {
            "Source" => DiagramSymbolKind.DmmSource,
            "Target" => DiagramSymbolKind.DmmTarget,
            _ => DiagramSymbolKind.DmmTransform
        };
        string accent = nodeKind switch
        {
            "Source" => "#1677FF",
            "Target" => "#52C41A",
            _ => "#FA8C16"
        };

        ExecuteEdit($"新建 DMM {nodeKind} 节点 {name}", doc =>
        {
            doc.DmmNodes.Add(new DmmNode { Id = id, Name = name, NodeKind = nodeKind, TransformationRule = rule });
            Diagram? diag = ResolveTypedDiagram(doc, diagramId, DiagramKind.DataMovement, "DMM · 数据移动与 ETL 血缘图");
            diag?.NodeSymbols.Add(new DiagramNodeSymbol
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = id,
                Kind = symKind,
                X = Math.Round(x, 1),
                Y = Math.Round(y, 1),
                Width = 220,
                Height = 86,
                AccentColor = accent
            });
        });

        return id;
    }

    /// <summary>新增元模型扩展定义（.xem Extension）。</summary>
    /// <param name="extension">扩展定义对象。</param>
    public void AddMetamodelExtension(MetamodelExtension extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        ExecuteEdit($"新增元模型扩展 {extension.Name}", doc => doc.MetamodelExtensions.Add(extension.Clone()));
    }

    /// <summary>保存或新增 GTL 自定义代码/文档生成模板。</summary>
    /// <param name="template">模板定义对象。</param>
    public void SaveCustomTemplate(CustomTemplateDef template)
    {
        ArgumentNullException.ThrowIfNull(template);
        ExecuteEdit($"保存 GTL 模板 {template.Name}", doc =>
        {
            int idx = doc.CustomTemplates.FindIndex(t => string.Equals(t.Id, template.Id, StringComparison.Ordinal));
            if (idx >= 0) doc.CustomTemplates[idx] = template.Clone();
            else doc.CustomTemplates.Add(template.Clone());
        });
    }

    /// <summary>执行物理模型向逻辑与概念模型的双向反向同步（PDM → LDM → CDM）。</summary>
    /// <param name="syncService">反向同步服务。</param>
    /// <returns>同步统计说明。</returns>
    public string ReverseSyncPhysicalToLogicalAndConceptual(IPhysicalToLogicalReverseSyncService syncService)
    {
        ArgumentNullException.ThrowIfNull(syncService);
        string summary = string.Empty;
        ExecuteEdit("双向反向同步 PDM → LDM → CDM", doc =>
        {
            summary = syncService.ReverseSyncPhysicalToLogicalAndConceptual(doc);
        });

        return summary;
    }

    /// <summary>切换当前仓库分支名，或签出/释放编辑锁。</summary>
    /// <param name="branchName">分支名。</param>
    /// <param name="checkedOutBy">锁定持有者（为空释放锁）。</param>
    public void UpdateRepositoryWorkspaceState(string branchName, string? checkedOutBy)
    {
        ExecuteEdit($"更新仓库分支 {branchName}", doc =>
        {
            if (!string.IsNullOrWhiteSpace(branchName))
            {
                doc.ActiveBranch = branchName.Trim();
            }

            doc.CheckedOutBy = string.IsNullOrWhiteSpace(checkedOutBy) ? null : checkedOutBy.Trim();
        });
    }

    /// <summary>切换当前会话 RBAC 权限角色（允许从只读 Reviewer 切回 Architect / Admin）。</summary>
    /// <param name="role">目标角色名（Admin / Architect / Reviewer）。</param>
    public void SetUserRole(string role)
    {
        if (string.IsNullOrWhiteSpace(role)) return;
        Document.CurrentUserRole = role.Trim();
        OnDocumentChanged();
    }

    /// <summary>按词汇表最长匹配尝试将中文显示名翻译为标准物理 Code。</summary>
    private static bool TryTranslateByGlossary(string displayName, IReadOnlyList<GlossaryTerm> terms, out string translated)
    {
        translated = string.Empty;
        if (string.IsNullOrWhiteSpace(displayName) || terms.Count == 0)
        {
            return false;
        }

        string working = displayName.Trim();
        bool matched = false;
        foreach (GlossaryTerm term in terms)
        {
            if (working.Contains(term.Name, StringComparison.Ordinal))
            {
                working = working.Replace(term.Name, term.StandardCode, StringComparison.Ordinal);
                matched = true;
            }
        }

        if (!matched)
        {
            return false;
        }

        // 仅保留合法英文标识符字符
        string cleaned = new(working.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_').ToArray());
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return false;
        }

        translated = cleaned;
        return true;
    }

    /// <summary>
    /// 触发 <see cref="DocumentChanged"/> 事件通知绑定视图刷新。
    /// </summary>
    private void OnDocumentChanged()
    {
        DocumentChanged?.Invoke(this, EventArgs.Empty);
    }
}
