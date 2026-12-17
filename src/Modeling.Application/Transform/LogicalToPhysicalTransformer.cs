using Modeling.Application.Sessions;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Transform;

/// <summary>
/// 逻辑数据模型到物理数据模型的正向转换器，将实体、标识符与关系映射为物理表、主键/唯一约束及外键，并完整保留 <c>SourceObjectId</c> 溯源链。
/// </summary>
public sealed class LogicalToPhysicalTransformer : ILogicalToPhysicalTransformer
{
    /// <summary>
    /// 初始化逻辑到物理模型转换器实例。
    /// </summary>
    public LogicalToPhysicalTransformer()
    {
    }

    /// <summary>
    /// 根据文档中的逻辑实体、逻辑关系与继承层次生成或同步对应的物理表、键、外键以及专属物理图纸。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <returns>包含新增或更新物理对象后的文档深拷贝。</returns>
    public ModelDocument Transform(ModelDocument document) => Transform(document, overrideInheritanceMode: null);

    /// <summary>
    /// 根据文档中的逻辑实体、逻辑关系与继承层次执行物理转换，并允许按 三种策略覆盖继承展开方式。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <param name="overrideInheritanceMode">可选继承物理化策略覆盖（为空时遵循每条继承自身配置）。</param>
    /// <returns>包含新增或更新物理对象后的文档深拷贝。</returns>
    public ModelDocument Transform(ModelDocument document, InheritanceGenerationMode? overrideInheritanceMode) =>
        Transform(document, overrideInheritanceMode, null);

    /// <summary>按照继承和审计字段选项生成物理模型，在当前转换所涉及的物理表上应用字段模板。</summary>
    public ModelDocument Transform(ModelDocument document, InheritanceGenerationMode? overrideInheritanceMode, PhysicalAuditColumnOptions? auditColumns)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (auditColumns?.Validate() is { } error) throw new ArgumentException(error, nameof(auditColumns));

        ModelDocument target = document.Clone();
        if (target.LogicalEntities.Count == 0)
        {
            return target;
        }

        string defaultSchema = DatabaseDialectDefaults.Schema(target.TargetDialect);

        if (!string.IsNullOrWhiteSpace(defaultSchema) && !target.Schemas.Contains(defaultSchema, StringComparer.OrdinalIgnoreCase))
        {
            target.Schemas.Add(defaultSchema);
        }

        Dictionary<string, Table> entityToTableMap = new(StringComparer.Ordinal);
        Dictionary<string, Column> attributeToColumnMap = new(StringComparer.Ordinal);

        // 第一步：将每个逻辑实体及其属性、标识符映射为物理表、列与候选键，并保留 SourceObjectId 追溯源对象
        foreach (LogicalEntity entity in target.LogicalEntities)
        {
            Table? existing = target.Tables.FirstOrDefault(table =>
                string.Equals(table.SourceObjectId, entity.Id, StringComparison.Ordinal));

            Table physicalTable = existing ?? new Table
            {
                Id = Guid.NewGuid().ToString("N"),
                Schema = defaultSchema,
                UsesDefaultSchema = true,
                SourceObjectId = entity.Id
            };

            physicalTable.DisplayName = entity.DisplayName;
            physicalTable.Code = string.IsNullOrWhiteSpace(entity.Code) ? entity.DisplayName : entity.Code;
            physicalTable.Comment = entity.Comment;

            // 同步属性为物理列，已有同源列保持其稳定 ID 不变
            List<Column> syncedColumns = [];
            foreach (LogicalAttribute attribute in entity.Attributes)
            {
                string columnCode = string.IsNullOrWhiteSpace(attribute.Code) ? attribute.DisplayName : attribute.Code;
                // 逻辑属性首次接管同名物理列（如上一轮的审计列）时复用列 ID，保证原索引和外键可继续定位。
                Column? existingColumn = physicalTable.Columns.FirstOrDefault(col =>
                    string.Equals(col.SourceObjectId, attribute.Id, StringComparison.Ordinal))
                    ?? physicalTable.Columns.FirstOrDefault(col => string.IsNullOrWhiteSpace(col.SourceObjectId)
                        && string.Equals(col.Code, columnCode, StringComparison.OrdinalIgnoreCase));

                Column physicalColumn = existingColumn ?? new Column
                {
                    Id = Guid.NewGuid().ToString("N"),
                    SourceObjectId = attribute.Id
                };

                physicalColumn.SourceObjectId = attribute.Id;
                physicalColumn.DisplayName = attribute.DisplayName;
                physicalColumn.Code = columnCode;
                physicalColumn.LogicalType = attribute.LogicalType;
                physicalColumn.Length = attribute.Length;
                physicalColumn.Precision = attribute.Precision;
                physicalColumn.Scale = attribute.Scale ?? (attribute.LogicalType == LogicalDataType.Decimal && attribute.Precision.HasValue ? 0 : null);
                physicalColumn.PreferNumeric = attribute.LogicalType == LogicalDataType.Decimal
                    && attribute.RawDataType?.StartsWith("N", StringComparison.OrdinalIgnoreCase) == true;
                physicalColumn.IsNullable = !attribute.IsMandatory;
                physicalColumn.Comment = attribute.Comment;

                syncedColumns.Add(physicalColumn);
                attributeToColumnMap[attribute.Id] = physicalColumn;
            }

            // 迁移主键可能在首列，物理端也可能调整过列位置。原位保留，避免重复生成出现虚假的列变更。
            for (int position = 0; position < physicalTable.Columns.Count; position++)
            {
                Column extraColumn = physicalTable.Columns[position];
                if (string.IsNullOrWhiteSpace(extraColumn.SourceObjectId)
                    && !syncedColumns.Any(col => string.Equals(col.Id, extraColumn.Id, StringComparison.Ordinal)))
                {
                    syncedColumns.Insert(Math.Min(position, syncedColumns.Count), extraColumn);
                }
            }

            physicalTable.Columns = syncedColumns;

            // 同步逻辑标识符为物理主键与唯一约束
            List<TableKey> syncedKeys = [];
            foreach (LogicalIdentifier identifier in entity.Identifiers)
            {
                List<string> keyColumnIds = identifier.AttributeIds
                    .Where(attrId => attributeToColumnMap.ContainsKey(attrId))
                    .Select(attrId => attributeToColumnMap[attrId].Id)
                    .ToList();

                if (keyColumnIds.Count == 0)
                {
                    continue;
                }

                // 主键列在物理层强制为 NOT NULL
                if (identifier.IsPrimary)
                {
                    foreach (string colId in keyColumnIds)
                    {
                        Column? pkCol = physicalTable.FindColumn(colId);
                        if (pkCol is not null)
                        {
                            pkCol.IsNullable = false;
                        }
                    }
                }

                TableKey? existingKey = physicalTable.Keys.FirstOrDefault(key =>
                    string.Equals(key.SourceObjectId, identifier.Id, StringComparison.Ordinal));

                TableKey physicalKey = existingKey ?? new TableKey
                {
                    Id = Guid.NewGuid().ToString("N"),
                    SourceObjectId = identifier.Id
                };

                physicalKey.IsPrimary = identifier.IsPrimary;
                physicalKey.Name = string.IsNullOrWhiteSpace(identifier.Name)
                    ? (identifier.IsPrimary ? $"PK_{physicalTable.Code}" : $"UQ_{physicalTable.Code}")
                    : identifier.Name;
                physicalKey.ColumnIds = keyColumnIds;
                syncedKeys.Add(physicalKey);
            }

            // 物理端额外定义的键及关联表迁移出的主键不来自逻辑标识符，需要保留其 ID。
            syncedKeys.AddRange(physicalTable.Keys.Where(key => string.IsNullOrEmpty(key.SourceObjectId)
                && (!key.IsPrimary || !syncedKeys.Any(k => k.IsPrimary))
                && key.ColumnIds.All(id => physicalTable.Columns.Any(column => column.Id == id))));
            physicalTable.Keys = syncedKeys;

            if (existing is null)
            {
                target.Tables.Add(physicalTable);
            }

            entityToTableMap[entity.Id] = physicalTable;
        }

        // 第二步：将逻辑关系映射为物理外键，并将父表主键列迁移到子表（支持复合主键迁移）
        foreach (LogicalRelationship relationship in target.LogicalRelationships)
        {
            if (!entityToTableMap.TryGetValue(relationship.ParentEntityId, out Table? parentTable)
                || !entityToTableMap.TryGetValue(relationship.ChildEntityId, out Table? childTable))
            {
                continue;
            }

            TableKey? parentPk = parentTable.GetPrimaryKey();
            if (parentPk is null || parentPk.ColumnIds.Count == 0)
            {
                continue;
            }

            ForeignKey? existingFk = target.ForeignKeys.FirstOrDefault(fk =>
                string.Equals(fk.SourceObjectId, relationship.Id, StringComparison.Ordinal));

            ForeignKey physicalFk = existingFk ?? new ForeignKey
            {
                Id = Guid.NewGuid().ToString("N"),
                SourceObjectId = relationship.Id
            };

            physicalFk.DisplayName = string.IsNullOrWhiteSpace(relationship.DisplayName)
                ? $"{childTable.DisplayName}→{parentTable.DisplayName}"
                : relationship.DisplayName;
            physicalFk.ConstraintName = string.IsNullOrWhiteSpace(relationship.Code)
                ? $"FK_{childTable.Code}_{parentTable.Code}"
                : relationship.Code;
            physicalFk.ParentTableId = parentTable.Id;
            physicalFk.ChildTableId = childTable.Id;
            physicalFk.ChildCardinality = ModelRelationEditor.Cardinality(relationship.ChildCardinality);
            physicalFk.TargetKeyId = parentPk.Id;
            physicalFk.Comment = relationship.Comment;
            var previousPairs = physicalFk.ColumnPairs;
            physicalFk.ColumnPairs = [];

            foreach (string parentColId in parentPk.ColumnIds)
            {
                Column? parentCol = parentTable.FindColumn(parentColId);
                if (parentCol is null)
                {
                    continue;
                }

                string fkColumnCode = $"{parentTable.Code}_{parentCol.Code}";
                // 改名时优先沿用已迁移列的稳定绑定，避免生成第二个子表外键列。
                string? previousId = previousPairs.FirstOrDefault(pair => pair.ParentColumnId == parentCol.Id)?.ChildColumnId;
                Column? childCol = childTable.Columns.FirstOrDefault(col => col.Id == previousId)
                    ?? childTable.Columns.FirstOrDefault(col =>
                    string.Equals(col.Code, fkColumnCode, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(col.Code, parentCol.Code, StringComparison.OrdinalIgnoreCase));

                if (childCol is null)
                {
                    childCol = new Column
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        DisplayName = $"{parentTable.DisplayName}{parentCol.DisplayName}",
                        Code = fkColumnCode,
                        LogicalType = parentCol.LogicalType,
                        Length = parentCol.Length,
                        Precision = parentCol.Precision,
                        Scale = parentCol.Scale,
                        PreferNumeric = parentCol.PreferNumeric,
                        IsNullable = relationship.ParentCardinality is CardinalityKind.ZeroOrOne or CardinalityKind.ZeroOrMany
                            && !relationship.IsIdentifying,
                        Comment = $"由逻辑关系 {relationship.DisplayName} 迁移生成"
                    };
                    childTable.Columns.Add(childCol);
                }

                // 再次转换时同步之前迁移的数值列，避免主外键小数位不一致。
                if (previousId == childCol.Id && string.IsNullOrEmpty(childCol.SourceObjectId)
                    && parentCol.LogicalType == LogicalDataType.Decimal && childCol.LogicalType == LogicalDataType.Decimal)
                {
                    childCol.Precision = parentCol.Precision;
                    childCol.Scale = parentCol.Scale;
                    childCol.PreferNumeric = parentCol.PreferNumeric;
                }

                // 若为标识依赖关系，则迁移列同时加入子表主键
                if (relationship.IsIdentifying)
                {
                    childCol.IsNullable = false;
                    TableKey? childPk = childTable.GetPrimaryKey();
                    if (childPk is null)
                    {
                        childPk = new TableKey
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Name = $"PK_{childTable.Code}",
                            IsPrimary = true
                        };
                        childTable.Keys.Add(childPk);
                    }

                    if (!childPk.ColumnIds.Contains(childCol.Id))
                    {
                        childPk.ColumnIds.Add(childCol.Id);
                    }
                }

                physicalFk.ColumnPairs.Add(new ForeignKeyColumnPair
                {
                    ParentColumnId = parentCol.Id,
                    ChildColumnId = childCol.Id
                });
            }

            if (physicalFk.ColumnPairs.Count == parentPk.ColumnIds.Count)
                SyncRelationshipIndex(childTable, physicalFk);

            if (existingFk is null)
            {
                target.ForeignKeys.Add(physicalFk);
            }
        }

        // 第二点五步：执行 实体继承物理化（支持父子分表 / 仅生成子表 / 仅生成父表单表继承）
        HashSet<string> removedTableIds = new(StringComparer.Ordinal);
        foreach (LogicalInheritance inh in target.LogicalInheritances)
        {
            if (!entityToTableMap.TryGetValue(inh.ParentEntityId, out Table? parentTable))
            {
                continue;
            }

            List<Table> childTables = inh.ChildEntityIds
                .Where(cid => entityToTableMap.ContainsKey(cid))
                .Select(cid => entityToTableMap[cid])
                .ToList();
            if (childTables.Count == 0)
            {
                continue;
            }

            InheritanceGenerationMode mode = overrideInheritanceMode ?? inh.GenerationMode;
            TableKey? parentPk = parentTable.GetPrimaryKey();

            if (mode == InheritanceGenerationMode.GenerateParentAndChildren)
            {
                // 策略 A：父子分表 — 每个子表继承父表主键列作为 PK+FK 并建立 1:1 标识外键指向父表
                foreach (Table childTable in childTables)
                {
                    if (parentPk is null || parentPk.ColumnIds.Count == 0)
                    {
                        continue;
                    }

                    string fkSourceId = $"INH:{inh.Id}:{childTable.Id}";
                    ForeignKey? existingFk = target.ForeignKeys.FirstOrDefault(fk =>
                        string.Equals(fk.SourceObjectId, fkSourceId, StringComparison.Ordinal));
                    ForeignKey inhFk = existingFk ?? new ForeignKey
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        SourceObjectId = fkSourceId
                    };

                    inhFk.DisplayName = $"{childTable.DisplayName}继承{parentTable.DisplayName}";
                    inhFk.ConstraintName = $"FK_{childTable.Code}_{parentTable.Code}_INH";
                    inhFk.ParentTableId = parentTable.Id;
                    inhFk.ChildTableId = childTable.Id;
                    inhFk.TargetKeyId = parentPk.Id;
                    inhFk.DeleteAction = ReferentialAction.Cascade;
                    inhFk.Comment = $"由继承「{inh.Name}」父子分表策略自动生成";
                    inhFk.ColumnPairs = [];

                    TableKey? childPk = childTable.GetPrimaryKey();
                    if (childPk is null)
                    {
                        childPk = new TableKey
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Name = $"PK_{childTable.Code}",
                            IsPrimary = true
                        };
                        childTable.Keys.Add(childPk);
                    }

                    foreach (string pColId in parentPk.ColumnIds)
                    {
                        Column? pCol = parentTable.FindColumn(pColId);
                        if (pCol is null) continue;

                        Column? cCol = childTable.Columns.FirstOrDefault(c =>
                            string.Equals(c.Code, pCol.Code, StringComparison.OrdinalIgnoreCase));
                        if (cCol is null)
                        {
                            cCol = new Column
                            {
                                Id = Guid.NewGuid().ToString("N"),
                                DisplayName = pCol.DisplayName,
                                Code = pCol.Code,
                                LogicalType = pCol.LogicalType,
                                Length = pCol.Length,
                                Precision = pCol.Precision,
                                Scale = pCol.Scale,
                                PreferNumeric = pCol.PreferNumeric,
                                IsNullable = false,
                                Comment = $"继承自父表 {parentTable.Code} 的主键列"
                            };
                            childTable.Columns.Insert(0, cCol);
                        }
                        else
                        {
                            cCol.IsNullable = false;
                        }

                        if (!childPk.ColumnIds.Contains(cCol.Id))
                        {
                            childPk.ColumnIds.Add(cCol.Id);
                        }

                        inhFk.ColumnPairs.Add(new ForeignKeyColumnPair
                        {
                            ParentColumnId = pCol.Id,
                            ChildColumnId = cCol.Id
                        });
                    }

                    if (existingFk is null)
                    {
                        target.ForeignKeys.Add(inhFk);
                    }
                }
            }
            else if (mode == InheritanceGenerationMode.GenerateChildrenOnly)
            {
                // 策略 B：仅生成子表 — 父表全部属性下推复制到每个子表，并移除父表
                foreach (Table childTable in childTables)
                {
                    TableKey? childPk = childTable.GetPrimaryKey();
                    int insertIdx = 0;
                    foreach (Column pCol in parentTable.Columns)
                    {
                        Column? existingCol = childTable.Columns.FirstOrDefault(c =>
                            string.Equals(c.Code, pCol.Code, StringComparison.OrdinalIgnoreCase));
                        if (existingCol is null)
                        {
                            Column pushed = new()
                            {
                                Id = Guid.NewGuid().ToString("N"),
                                DisplayName = pCol.DisplayName,
                                Code = pCol.Code,
                                LogicalType = pCol.LogicalType,
                                Length = pCol.Length,
                                Precision = pCol.Precision,
                                Scale = pCol.Scale,
                                PreferNumeric = pCol.PreferNumeric,
                                IsNullable = pCol.IsNullable,
                                Comment = string.IsNullOrWhiteSpace(pCol.Comment) ? $"继承自 {parentTable.DisplayName}" : pCol.Comment
                            };
                            childTable.Columns.Insert(insertIdx++, pushed);
                            if (parentPk is not null && parentPk.ColumnIds.Contains(pCol.Id))
                            {
                                if (childPk is null)
                                {
                                    childPk = new TableKey { Id = Guid.NewGuid().ToString("N"), Name = $"PK_{childTable.Code}", IsPrimary = true };
                                    childTable.Keys.Add(childPk);
                                }
                                if (!childPk.ColumnIds.Contains(pushed.Id)) childPk.ColumnIds.Add(pushed.Id);
                            }
                        }
                    }
                }

                removedTableIds.Add(parentTable.Id);
            }
            else if (mode == InheritanceGenerationMode.GenerateParentOnly)
            {
                // 策略 C：仅生成父表（单表继承）— 子表全部属性上提至父表并设为可空，追加 DISCRIMINATOR 区分列，移除子表
                if (!parentTable.Columns.Any(c => string.Equals(c.Code, "DISCRIMINATOR", StringComparison.OrdinalIgnoreCase)))
                {
                    parentTable.Columns.Add(new Column
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        DisplayName = "子类型区分码",
                        Code = "DISCRIMINATOR",
                        LogicalType = LogicalDataType.NVarChar,
                        Length = 64,
                        IsNullable = false,
                        Comment = $"单表继承「{inh.Name}」类型区分列"
                    });
                }

                foreach (Table childTable in childTables)
                {
                    foreach (Column cCol in childTable.Columns)
                    {
                        if (!parentTable.Columns.Any(p => string.Equals(p.Code, cCol.Code, StringComparison.OrdinalIgnoreCase)))
                        {
                            parentTable.Columns.Add(new Column
                            {
                                Id = Guid.NewGuid().ToString("N"),
                                DisplayName = cCol.DisplayName,
                                Code = cCol.Code,
                                LogicalType = cCol.LogicalType,
                                Length = cCol.Length,
                                Precision = cCol.Precision,
                                Scale = cCol.Scale,
                                PreferNumeric = cCol.PreferNumeric,
                                IsNullable = true,
                                Comment = $"由子实体 {childTable.DisplayName} 上提合并"
                            });
                        }
                    }

                    removedTableIds.Add(childTable.Id);
                }
            }
        }

        if (removedTableIds.Count > 0)
        {
            target.Tables.RemoveAll(t => removedTableIds.Contains(t.Id));
            target.ForeignKeys.RemoveAll(fk => removedTableIds.Contains(fk.ParentTableId) || removedTableIds.Contains(fk.ChildTableId));
            foreach (string key in entityToTableMap.Keys.Where(k => removedTableIds.Contains(entityToTableMap[k].Id)).ToList())
            {
                entityToTableMap.Remove(key);
            }
        }

        // 第三步：为本次逻辑转换生成或刷新专属物理视图图纸
        Diagram? convertedDiagram = target.Diagrams.FirstOrDefault(diagram =>
            string.Equals(diagram.Name, "逻辑转换物理视图", StringComparison.Ordinal));

        if (convertedDiagram is null)
        {
            convertedDiagram = new Diagram
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "逻辑转换物理视图",
                Description = "由逻辑数据模型自动正向转换生成的物理 ER 图纸"
            };
            target.Diagrams.Add(convertedDiagram);
        }

        int index = 0;
        foreach (Table table in entityToTableMap.Values)
        {
            auditColumns?.ApplyTo(table);
            if (!convertedDiagram.TableSymbols.Any(sym => string.Equals(sym.TableId, table.Id, StringComparison.Ordinal)))
            {
                int colIndex = index % 3;
                int rowIndex = index / 3;
                convertedDiagram.TableSymbols.Add(new TableSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    TableId = table.Id,
                    X = 60 + colIndex * 310,
                    Y = 60 + rowIndex * 240,
                    Width = 248,
                    Height = Math.Max(140, 56 + table.Columns.Count * 24),
                    AccentColor = "#722ED1"
                });
            }

            index++;
        }

        foreach (ForeignKey fk in target.ForeignKeys)
        {
            TableSymbol? sourceSym = convertedDiagram.TableSymbols.FirstOrDefault(sym => string.Equals(sym.TableId, fk.ChildTableId, StringComparison.Ordinal));
            TableSymbol? targetSym = convertedDiagram.TableSymbols.FirstOrDefault(sym => string.Equals(sym.TableId, fk.ParentTableId, StringComparison.Ordinal));
            if (sourceSym is not null && targetSym is not null
                && !convertedDiagram.ForeignKeySymbols.Any(sym => string.Equals(sym.ForeignKeyId, fk.Id, StringComparison.Ordinal)))
            {
                convertedDiagram.ForeignKeySymbols.Add(new ForeignKeySymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ForeignKeyId = fk.Id,
                    SourceTableSymbolId = sourceSym.Id,
                    TargetTableSymbolId = targetSym.Id,
                    ShowLabel = true
                });
            }
        }

        return target;
    }

    /// <summary>按外键列顺序同步子表索引。已有可用索引或键覆盖相同前缀时不重复创建。</summary>
    private static void SyncRelationshipIndex(Table table, ForeignKey fk)
    {
        var ids = fk.ColumnPairs.Select(pair => pair.ChildColumnId).ToArray();
        var current = table.Indexes.FirstOrDefault(i => i.GeneratedForForeignKeyId == fk.Id);
        bool Covers(IEnumerable<string> columns) => columns.Take(ids.Length).SequenceEqual(ids);
        if (table.Keys.Any(key => Covers(key.ColumnIds)) ||
            table.Indexes.Any(i => i != current && !i.IsDisabled && string.IsNullOrWhiteSpace(i.FilterExpression)
                && Covers(i.Columns.Select(c => c.ColumnId))))
        {
            if (current != null) table.Indexes.Remove(current);
            return;
        }

        string stem = fk.ConstraintName.EndsWith("_FK", StringComparison.OrdinalIgnoreCase)
            ? fk.ConstraintName[..^3] : fk.ConstraintName;
        var names = table.Indexes.Where(i => i != current).Select(i => i.Name)
            .Concat(table.Keys.Select(k => k.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name;
        int ordinal = 1;
        do
        {
            string suffix = ordinal == 1 ? "_FK" : $"_FK_{ordinal}";
            name = stem[..Math.Min(stem.Length, 128 - suffix.Length)] + suffix;
            ordinal++;
        } while (names.Contains(name));

        if (current == null)
        {
            current = new TableIndex { GeneratedForForeignKeyId = fk.Id };
            table.Indexes.Add(current);
        }
        current.Name = name;
        if (!ids.SequenceEqual(current.Columns.Select(c => c.ColumnId)))
            current.Columns = ids.Select(id => new IndexColumn { ColumnId = id }).ToList();
    }
}
