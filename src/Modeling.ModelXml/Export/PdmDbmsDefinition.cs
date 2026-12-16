using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Export;

/// <summary>记录 SP06 安装资源中精确匹配的 DBMS 文件及其公开对象标识。</summary>
/// <param name="Name">资源的源文件显示名。</param>
/// <param name="Code">DBMS 资源编码。</param>
/// <param name="FileName">XDB 目录中可由源文件定位的文件名。</param>
/// <param name="ObjectId">资源内部数据库定义的 ObjectID。</param>
internal sealed record PdmDbmsDefinition(string Name, string Code, string FileName, string ObjectId)
{
    /// <summary>根据实际安装文件选取同版本资源；没有该版本时保留调用方的原始目标并省略资源链接。</summary>
    /// <param name="dialect">当前模型的数据库类型。</param>
    /// <param name="version">模型的数据库版本。</param>
    /// <returns>精确匹配的定义；未收录时为空。</returns>
    public static PdmDbmsDefinition? Find(DatabaseDialectKind dialect, string version)
    {
        return (dialect, version.Trim().ToUpperInvariant()) switch
        {
            (DatabaseDialectKind.SqlServer, "2005") => new("Microsoft SQL Server 2005", "MSSQLSRV2005", "sqlsv2k5.xdb", "030105E8-1DFA-4990-B2C8-DEB36D9D8D09"),
            (DatabaseDialectKind.SqlServer, "2008") => new("Microsoft SQL Server 2008", "MSSQLSRV2008", "sqlsv2k8.xdb", "F5C20738-B05A-4F70-BC90-9B5EB9437766"),
            (DatabaseDialectKind.SqlServer, "2012") => new("Microsoft SQL Server 2012", "MSSQLSRV2012", "sqlsv2012.xdb", "F5C20738-B05A-4F70-BC90-9B5EB9437765"),
            (DatabaseDialectKind.SqlServer, "2014") => new("Microsoft SQL Server 2014", "MSSQLSRV2014", "sqlsv2014.xdb", "49106F9E-F946-45DB-871A-64C75D3FA370"),
            (DatabaseDialectKind.SqlServer, "2016") => new("Microsoft SQL Server 2016", "MSSQLSRV2016", "sqlsv2016.xdb", "9AA965AB-581D-4C13-8165-852F9A00B38F"),
            (DatabaseDialectKind.SqlServer, "2017") => new("Microsoft SQL Server 2017", "MSSQLSRV2017", "sqlsv2017.xdb", "E8045424-6406-4D7B-924F-B041C2BA2DC5"),
            (DatabaseDialectKind.SqlAnywhere, "11") => new("Sybase SQL Anywhere 11", "SYASA11", "syasa110.xdb", "9C2029CC-5AF2-4828-AA6C-11C184EF93D8"),
            (DatabaseDialectKind.SqlAnywhere, "12") => new("Sybase SQL Anywhere 12", "SYASA12", "syasa120.xdb", "B2B54B83-1563-48B2-8C35-1C370B4B3DB3"),
            (DatabaseDialectKind.SqlAnywhere, "16") => new("SAP SQL Anywhere 16", "SYASA16", "syasa160.xdb", "3B3AB5FF-1A72-461F-BF3E-50C5C86A7DCB"),
            (DatabaseDialectKind.SqlAnywhere, "17") => new("SAP SQL Anywhere 17", "SYASA17", "syasa170.xdb", "C3190EE4-ACE0-49A9-9E8D-1BB97CADEAD5"),
            (DatabaseDialectKind.PostgreSql, "8") => new("PostgreSQL 8", "PGSQL80", "pgsql8.xdb", "8AF15AEA-CCBC-4EDC-B468-7DB8DB5300B2"),
            (DatabaseDialectKind.PostgreSql, "9.X") => new("PostgreSQL 9.x", "PGSQL9", "pgsql9.xdb", "83063C86-4E0A-4954-BF00-620C0D0F02D8"),
            (DatabaseDialectKind.MySql, "4.0") => new("MySQL 4.0", "MySQL 4.0", "mysql40.xdb", "EE04E2B6-E353-4E8F-BCD6-29E0AF57F7C8"),
            (DatabaseDialectKind.MySql, "5.0") => new("MySQL 5.0", "MYSQL50", "mysql50.xdb", "F4F16ECD-F2F1-4006-AF6F-638D5C65F35E"),
            (DatabaseDialectKind.Oracle, "10G") => new("ORACLE Version 10g", "ORACLE10g", "oracl10g.xdb", "92EAD7D1-CC48-4A70-BCD1-8AB4B082FD0A"),
            (DatabaseDialectKind.Oracle, "10GR2") => new("ORACLE Version 10gR2", "ORACLE10gR2", "ora10gR2.xdb", "04DFD581-D1C0-43E8-B9AE-01951ECAB445"),
            (DatabaseDialectKind.Oracle, "11G") => new("ORACLE Version 11g", "ORA11GR1", "ora11g.xdb", "BAE632F3-AC04-4059-9893-259ABA89351C"),
            (DatabaseDialectKind.Oracle, "12C") => new("ORACLE Version 12c", "ORA12C", "ora12c.xdb", "98BA04BA-A57D-4D49-B10B-493329A7854F"),
            (DatabaseDialectKind.Db2, "9.0") => new("IBM DB2 UDB 9.0 Common Server", "DB2UDB9", "db2cs9.xdb", "6E9F695C-740C-4D3C-B3FD-9E14B102EADD"),
            (DatabaseDialectKind.Db2, "9.5") => new("IBM DB2 UDB 9.5 Common Server", "DB2UDB95", "db2cs95.xdb", "2C78A16C-F477-4398-80A0-8AE8F1531CB1"),
            (DatabaseDialectKind.Db2, "9.7") => new("IBM DB2 UDB 9.7 Common Server", "DB2UDB97", "db2cs97.xdb", "8B0CBAFD-AE2D-4AA7-B1B8-6DE7476FDC2C"),
            (DatabaseDialectKind.Db2, "10.X") => new("IBM DB2 Version 10.x for Linux, UNIX, and Windows", "DB2UDB10", "db2cs10.xdb", "F27E3A6E-E434-45E9-BFAF-80FE56AB3201"),
            (DatabaseDialectKind.Db2, "11.X") => new("IBM DB2 Version 11.x for Linux, UNIX, and Windows", "DB2LUW11", "db2cs11.xdb", "75A09F72-5DDF-40B3-B02A-C86A11081129"),
            (DatabaseDialectKind.SapHana, "1.0") => new("SAP HANA 1.0 Database", "SAPHANA10", "HanaDB10.xdb", "2383C700-321F-4FB4-A3EB-331FCB1E17EF"),
            (DatabaseDialectKind.SapHana, "2.0") => new("SAP HANA 2.0 Database", "SAPHANA20", "HanaDB20.xdb", "94AE73CC-57A2-4188-A3BC-407165B74417"),
            _ => null
        };
    }
}
