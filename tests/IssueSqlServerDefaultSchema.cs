#:project ../src/Modeling.Database/Modeling.Database.csproj

using Modeling.Application.Validation;
using Modeling.Database.Dialects;
using Modeling.Database.ReverseEngineering;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

// dotnet run --file tests/IssueSqlServerDefaultSchema.cs
var registry = new DdlGeneratorRegistry(new ModelValidator());
var reader = new SqlScriptCatalogReader();
const DatabaseDialectKind dialect = DatabaseDialectKind.SqlServer;
var catalog = reader.ParseFromSqlScript("""
    create table dbo.ParentTable (ID int not null, constraint PK_Parent primary key (ID));
    create table dbo.ChildTable (ParentID int not null);
    create index IX_Child on dbo.ChildTable (ParentID);
    alter table dbo.ChildTable add constraint FK_Child foreign key (ParentID) references dbo.ParentTable (ID);
    """, dialect, "默认架构");
var model = new ModelDocument { TargetDialect = dialect, Tables = catalog.Tables, ForeignKeys = catalog.ForeignKeys };
foreach (var table in model.Tables)
{
    table.Comment = "表 " + table.Code;
    table.Columns.Single().Comment = "字段 'ID'";
}

foreach (bool batch in new[] { true, false })
{
    var options = new SqlServerScriptOptions { BatchSeparator = batch };
    string sql = registry.GenerateScript(model, options).FullScript;
    if (sql.Contains("dbo", StringComparison.OrdinalIgnoreCase) || !sql.Contains("create table ChildTable (") ||
        !sql.Contains("on ChildTable (") || !sql.Contains("references ParentTable (") ||
        sql.Split("declare @ModelyxSchema sysname = schema_name()").Length - 1 != (batch ? 0 : 1) ||
        sql.Split("declare @CurrentUser sysname").Length - 1 != (batch ? 4 : 0))
        throw new InvalidOperationException(sql);

    var imported = reader.ParseFromSqlScript(sql, dialect, "回读");
    foreach (var table in model.Tables)
    {
        var copy = imported.Tables.Single(t => t.Code == table.Code);
        if (copy.Comment != table.Comment || copy.Columns.Single().Comment != table.Columns.Single().Comment)
            throw new InvalidOperationException($"表或列描述回读失败 {table.Code}");
    }
    Console.WriteLine($"PASS 默认架构、索引、外键和描述回读 GO={batch}");
}

string qualified = registry.GenerateScript(model, new SqlServerScriptOptions { IncludeDbo = true }).FullScript;
if (!qualified.Contains("create table dbo.ChildTable") || !qualified.Contains("N'SCHEMA', N'dbo'") ||
    !registry.GetGenerator(dialect).Generate(model).FullScript.Contains("CREATE TABLE dbo.ChildTable") ||
    registry.GenerateScript(model).FullScript != registry.GetPreviewGenerator(dialect).Generate(model).FullScript)
    throw new InvalidOperationException("显式 dbo 或数据库执行计划发生变化");
Console.WriteLine("PASS 显式 dbo 和直接执行计划");

model.Tables.Single(t => t.Code == "ParentTable").Schema = "sales";
string mixed = registry.GenerateScript(model, new SqlServerScriptOptions { QuoteAll = true }).FullScript;
if (!mixed.Contains("create table [sales].[ParentTable]") || !mixed.Contains("references [sales].[ParentTable]") ||
    !mixed.Contains("N'SCHEMA', N'sales'") || !mixed.Contains("create table [ChildTable]"))
    throw new InvalidOperationException(mixed);
Console.WriteLine("PASS 跨架构引用和方括号");

model.Sequences.Add(new() { Name = "ItemSequence" });
model.Views.Add(new() { Code = "ItemView", SqlQuery = "SELECT 1 AS ItemID" });
model.StoredProcedures.Add(new() { Name = "ReadItems" });
model.Synonyms.Add(new() { Name = "ItemAlias", TargetObjectName = "sales.ParentTable" });
string objects = registry.GenerateScript(model).FullScript;
if (!objects.Contains("CREATE SEQUENCE ItemSequence ") || !objects.Contains("CREATE VIEW ItemView AS") ||
    !objects.Contains("CREATE PROCEDURE ReadItems") || !objects.Contains("CREATE SYNONYM ItemAlias FOR sales.ParentTable"))
    throw new InvalidOperationException(objects);
Console.WriteLine("PASS 序列、视图、存储过程和同义词");

var sample = reader.ParseFromSqlScript("""
    create table Article (ID numeric(19) not null, ARTICLE_PUBLICATION_STATUS varchar(64) not null default '0');
    """, dialect, "格式回归").Tables.Single();
sample.Columns[0].DialectTypeOverride = "numeric(19)";
string layout = registry.GenerateScript(new ModelDocument { TargetDialect = dialect, Tables = [sample] }).FullScript;
if (!layout.Contains("   ID                   numeric(19,0)        not null,\r\n" +
                     "   ARTICLE_PUBLICATION_STATUS varchar(64)          not null default '0'\r\n)\r\ngo\r\n"))
    throw new InvalidOperationException(layout);
Console.WriteLine("PASS 三空格缩进、固定列宽、数值精度和默认值");

// 可传入参考 SQL 文件，用与实际导出一致的 UTF-8 无 BOM 编码逐字节核对回读结果。
foreach (string path in args)
{
    var source = reader.ParseFromSqlScript(File.ReadAllText(path), dialect, Path.GetFileName(path));
    var snapshot = new ModelDocument { TargetDialect = dialect, Tables = source.Tables, ForeignKeys = source.ForeignKeys };
    string generated = registry.GenerateScript(snapshot).FullScript;
    if (snapshot.Tables.Count == 0 || !File.ReadAllBytes(path).SequenceEqual(System.Text.Encoding.UTF8.GetBytes(generated)))
        throw new InvalidOperationException($"生成脚本与参考文件有差异 {path}");
    Console.WriteLine($"PASS 逐字节对比 {Path.GetFileName(path)}");
}
