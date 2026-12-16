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
using Modeling.Domain.XmlSchema;

namespace Modeling.Application.Samples;

/// <summary>
/// 提供内置全模型企业综合演示工厂，开箱涵盖 全部核心模型与可视化图纸：
/// PDM（复合外键、循环外键、多图共享表、视图、触发器、存储过程）、CDM（DataItem、M:N 多对多、继承）、
/// LDM（逻辑 ER 图）、BPM（三泳道订单履约流程图）、OOM（UML 类/接口/抽象类/枚举图）以及 PRJ（多模型依赖图）。
/// </summary>
public static class SampleModelFactory
{
    /// <summary>
    /// 创建默认的综合全模型演示文档，启动即可在多张图纸间自由切换、拖拽、转换与生成代码/DDL/报表。
    /// </summary>
    /// <returns>结构完整、通过零错误校验的全模型演示文档。</returns>
    public static ModelDocument CreateEnterpriseSampleDocument()
    {
        // ========== 1. PDM 物理数据模型 ==========
        const string customersId = "tbl_customers";
        const string ordersId = "tbl_orders";
        const string orderItemsId = "tbl_order_items";
        const string departmentsId = "tbl_departments";
        const string employeesId = "tbl_employees";

        Column custId = new() { Id = "col_cust_id", DisplayName = "客户编号", Code = "CustomerId", LogicalType = LogicalDataType.BigInteger, IsNullable = false, IsIdentity = true, Comment = "客户主键" };
        Column custName = new() { Id = "col_cust_name", DisplayName = "客户名称", Code = "CustomerName", LogicalType = LogicalDataType.NVarChar, Length = 120, IsNullable = false, Comment = "客户全称" };
        Column custEmail = new() { Id = "col_cust_email", DisplayName = "电子邮箱", Code = "Email", LogicalType = LogicalDataType.VarChar, Length = 160, IsNullable = false, Comment = "唯一联系邮箱" };
        Column custRegion = new() { Id = "col_cust_region", DisplayName = "所属区域", Code = "RegionCode", LogicalType = LogicalDataType.VarChar, Length = 32, IsNullable = true, Comment = "区域编码" };
        TableKey custPk = new() { Id = "key_cust_pk", Name = "PK_Customers", IsPrimary = true, ColumnIds = [custId.Id] };
        TableKey custUqEmail = new() { Id = "key_cust_email", Name = "UQ_Customers_Email", IsPrimary = false, ColumnIds = [custEmail.Id] };
        Table customers = new()
        {
            Id = customersId,
            Schema = "dbo",
            PackageName = "主数据域",
            DisplayName = "客户主表",
            Code = "Customers",
            Comment = "存放企业签约客户主数据",
            Columns = [custId, custName, custEmail, custRegion],
            Keys = [custPk, custUqEmail],
            Indexes = [new TableIndex { Id = "idx_cust_region", Name = "IX_Customers_RegionCode", Columns = [new IndexColumn { ColumnId = custRegion.Id, Direction = IndexSortDirection.Ascending }] }]
        };

        Column ordTenantId = new() { Id = "col_ord_tenant", DisplayName = "租户标识", Code = "TenantId", LogicalType = LogicalDataType.Integer, IsNullable = false, Comment = "多租户隔离键" };
        Column ordId = new() { Id = "col_ord_id", DisplayName = "订单编号", Code = "OrderId", LogicalType = LogicalDataType.BigInteger, IsNullable = false, Comment = "租户内唯一订单号" };
        Column ordCustId = new() { Id = "col_ord_cust", DisplayName = "下单客户", Code = "CustomerId", LogicalType = LogicalDataType.BigInteger, IsNullable = false, Comment = "关联客户主键" };
        Column ordTotal = new() { Id = "col_ord_total", DisplayName = "订单总额", Code = "TotalAmount", LogicalType = LogicalDataType.Decimal, Precision = 18, Scale = 2, IsNullable = false, DefaultValue = "0", Comment = "含税总金额" };
        Column ordCreatedAt = new() { Id = "col_ord_created", DisplayName = "下单时间", Code = "CreatedAt", LogicalType = LogicalDataType.DateTime, IsNullable = false, Comment = "订单创建时间" };
        TableKey ordersPk = new() { Id = "key_orders_pk", Name = "PK_Orders", IsPrimary = true, ColumnIds = [ordTenantId.Id, ordId.Id] };
        Table orders = new()
        {
            Id = ordersId,
            Schema = "dbo",
            PackageName = "核心交易域",
            DisplayName = "销售订单",
            Code = "Orders",
            Comment = "采用复合主键（TenantId, OrderId）的多租户订单主表",
            Columns = [ordTenantId, ordId, ordCustId, ordTotal, ordCreatedAt],
            Keys = [ordersPk],
            CheckConstraints = [new CheckConstraint { Id = "ck_ord_total", Name = "CK_Orders_TotalAmount_NonNegative", Expression = "TotalAmount >= 0", Comment = "订单金额不可为负" }],
            Indexes =
            [
                new TableIndex
                {
                    Id = "idx_orders_cust_date",
                    Name = "IX_Orders_Customer_CreatedAt",
                    Columns =
                    [
                        new IndexColumn { ColumnId = ordCustId.Id, Direction = IndexSortDirection.Ascending },
                        new IndexColumn { ColumnId = ordCreatedAt.Id, Direction = IndexSortDirection.Descending }
                    ]
                }
            ]
        };

        Column itemTenantId = new() { Id = "col_item_tenant", DisplayName = "租户标识", Code = "TenantId", LogicalType = LogicalDataType.Integer, IsNullable = false };
        Column itemOrderId = new() { Id = "col_item_order", DisplayName = "订单编号", Code = "OrderId", LogicalType = LogicalDataType.BigInteger, IsNullable = false };
        Column itemLineNo = new() { Id = "col_item_lineno", DisplayName = "明细行号", Code = "LineNo", LogicalType = LogicalDataType.Integer, IsNullable = false };
        Column itemSku = new() { Id = "col_item_sku", DisplayName = "商品编码", Code = "SkuCode", LogicalType = LogicalDataType.VarChar, Length = 64, IsNullable = false };
        Column itemQty = new() { Id = "col_item_qty", DisplayName = "购买数量", Code = "Quantity", LogicalType = LogicalDataType.Integer, IsNullable = false };
        TableKey itemsPk = new() { Id = "key_items_pk", Name = "PK_OrderItems", IsPrimary = true, ColumnIds = [itemTenantId.Id, itemOrderId.Id, itemLineNo.Id] };
        Table orderItems = new()
        {
            Id = orderItemsId,
            Schema = "dbo",
            PackageName = "核心交易域",
            DisplayName = "订单明细",
            Code = "OrderItems",
            Comment = "通过复合外键关联销售订单主表",
            Columns = [itemTenantId, itemOrderId, itemLineNo, itemSku, itemQty],
            Keys = [itemsPk]
        };

        Column deptId = new() { Id = "col_dept_id", DisplayName = "部门编号", Code = "DepartmentId", LogicalType = LogicalDataType.Integer, IsNullable = false, IsIdentity = true };
        Column deptName = new() { Id = "col_dept_name", DisplayName = "部门名称", Code = "DepartmentName", LogicalType = LogicalDataType.NVarChar, Length = 80, IsNullable = false };
        Column deptMgrId = new() { Id = "col_dept_mgr", DisplayName = "负责人编号", Code = "ManagerEmployeeId", LogicalType = LogicalDataType.Integer, IsNullable = true, Comment = "指向员工表的循环外键列" };
        TableKey deptPk = new() { Id = "key_dept_pk", Name = "PK_Departments", IsPrimary = true, ColumnIds = [deptId.Id] };
        Table departments = new()
        {
            Id = departmentsId,
            Schema = "dbo",
            PackageName = "组织人事域",
            DisplayName = "组织部门",
            Code = "Departments",
            Comment = "与员工表形成合法的循环外键关系",
            Columns = [deptId, deptName, deptMgrId],
            Keys = [deptPk]
        };

        Column empId = new() { Id = "col_emp_id", DisplayName = "员工编号", Code = "EmployeeId", LogicalType = LogicalDataType.Integer, IsNullable = false, IsIdentity = true };
        Column empName = new() { Id = "col_emp_name", DisplayName = "员工姓名", Code = "EmployeeName", LogicalType = LogicalDataType.NVarChar, Length = 80, IsNullable = false };
        Column empDeptId = new() { Id = "col_emp_dept", DisplayName = "归属部门", Code = "DepartmentId", LogicalType = LogicalDataType.Integer, IsNullable = false };
        TableKey empPk = new() { Id = "key_emp_pk", Name = "PK_Employees", IsPrimary = true, ColumnIds = [empId.Id] };
        Table employees = new()
        {
            Id = employeesId,
            Schema = "dbo",
            PackageName = "组织人事域",
            DisplayName = "员工档案",
            Code = "Employees",
            Comment = "所属部门引用组织部门表，同时被部门负责人外键引用",
            Columns = [empId, empName, empDeptId],
            Keys = [empPk]
        };

        ForeignKey fkOrdersCustomers = new() { Id = "fk_orders_customers", DisplayName = "订单归属客户", ConstraintName = "FK_Orders_Customers", ParentTableId = customersId, ChildTableId = ordersId, TargetKeyId = custPk.Id, ColumnPairs = [new ForeignKeyColumnPair { ParentColumnId = custId.Id, ChildColumnId = ordCustId.Id }], UpdateAction = ReferentialAction.NoAction, DeleteAction = ReferentialAction.Restrict };
        ForeignKey fkItemsOrders = new() { Id = "fk_items_orders", DisplayName = "明细归属订单（复合外键）", ConstraintName = "FK_OrderItems_Orders", ParentTableId = ordersId, ChildTableId = orderItemsId, TargetKeyId = ordersPk.Id, ColumnPairs = [new ForeignKeyColumnPair { ParentColumnId = ordTenantId.Id, ChildColumnId = itemTenantId.Id }, new ForeignKeyColumnPair { ParentColumnId = ordId.Id, ChildColumnId = itemOrderId.Id }], UpdateAction = ReferentialAction.NoAction, DeleteAction = ReferentialAction.Cascade };
        ForeignKey fkEmpDept = new() { Id = "fk_emp_dept", DisplayName = "员工所属部门", ConstraintName = "FK_Employees_Departments", ParentTableId = departmentsId, ChildTableId = employeesId, TargetKeyId = deptPk.Id, ColumnPairs = [new ForeignKeyColumnPair { ParentColumnId = deptId.Id, ChildColumnId = empDeptId.Id }], UpdateAction = ReferentialAction.NoAction, DeleteAction = ReferentialAction.NoAction };
        ForeignKey fkDeptMgr = new() { Id = "fk_dept_mgr", DisplayName = "部门负责人（循环外键）", ConstraintName = "FK_Departments_Manager", ParentTableId = employeesId, ChildTableId = departmentsId, TargetKeyId = empPk.Id, ColumnPairs = [new ForeignKeyColumnPair { ParentColumnId = empId.Id, ChildColumnId = deptMgrId.Id }], UpdateAction = ReferentialAction.NoAction, DeleteAction = ReferentialAction.SetNull };

        DatabaseView activeOrdersView = new()
        {
            Id = "view_customer_orders",
            Schema = "dbo",
            DisplayName = "客户订单汇总视图",
            Code = "VW_CustomerOrderSummary",
            SqlQuery = "SELECT c.CustomerId, c.CustomerName, COUNT(o.OrderId) AS OrderCount, SUM(o.TotalAmount) AS TotalSpent FROM dbo.Customers c LEFT JOIN dbo.Orders o ON c.CustomerId = o.CustomerId GROUP BY c.CustomerId, c.CustomerName",
            Comment = "汇总每位客户的订单数与消费总额"
        };

        DatabaseTrigger orderAuditTrigger = new()
        {
            Id = "tr_orders_audit",
            TableId = ordersId,
            Name = "TR_Orders_AuditTimestamp",
            Timing = "AFTER",
            Event = "INSERT, UPDATE",
            BodySql = "-- 订单变更审计触发逻辑",
            Comment = "在订单写入或更新时触发审计记录"
        };

        StoredProcedure calcOrderProc = new()
        {
            Id = "sp_recalc_order",
            Schema = "dbo",
            Name = "SP_RecalculateOrderTotal",
            ParametersSignature = "@TenantId INT, @OrderId BIGINT",
            BodySql = "SELECT COUNT(*) AS LineCount FROM dbo.OrderItems WHERE TenantId = @TenantId AND OrderId = @OrderId;",
            Comment = "重新汇总指定订单的明细行统计"
        };

        TableSymbol symCustMain = new() { Id = "sym_main_cust", TableId = customersId, X = 48, Y = 48, Width = 252, Height = 160, AccentColor = "#1677FF" };
        TableSymbol symOrdMain = new() { Id = "sym_main_ord", TableId = ordersId, X = 390, Y = 44, Width = 264, Height = 184, AccentColor = "#1677FF" };
        TableSymbol symItemsMain = new() { Id = "sym_main_items", TableId = orderItemsId, X = 736, Y = 40, Width = 256, Height = 184, AccentColor = "#13C2C2" };
        TableSymbol symDeptMain = new() { Id = "sym_main_dept", TableId = departmentsId, X = 48, Y = 296, Width = 256, Height = 136, AccentColor = "#FA8C16" };
        TableSymbol symEmpMain = new() { Id = "sym_main_emp", TableId = employeesId, X = 384, Y = 296, Width = 256, Height = 136, AccentColor = "#722ED1" };
        DiagramNodeSymbol symViewMain = new() { Id = "sym_main_view", ModelObjectId = activeOrdersView.Id, Kind = DiagramSymbolKind.DatabaseView, X = 736, Y = 296, Width = 256, Height = 128, AccentColor = "#13C2C2" };

        Diagram mainPdmDiagram = new()
        {
            Id = "diag_main",
            Name = "PDM · 企业核心物理总图",
            Kind = DiagramKind.PhysicalEr,
            Description = "包含复合外键、循环外键（部门⇄员工）与物理视图卡片的完整物理模型",
            TableSymbols = [symCustMain, symOrdMain, symItemsMain, symDeptMain, symEmpMain],
            ForeignKeySymbols =
            [
                new ForeignKeySymbol { Id = "fksym_1", ForeignKeyId = fkOrdersCustomers.Id, SourceTableSymbolId = symOrdMain.Id, TargetTableSymbolId = symCustMain.Id },
                new ForeignKeySymbol { Id = "fksym_2", ForeignKeyId = fkItemsOrders.Id, SourceTableSymbolId = symItemsMain.Id, TargetTableSymbolId = symOrdMain.Id },
                new ForeignKeySymbol { Id = "fksym_3", ForeignKeyId = fkEmpDept.Id, SourceTableSymbolId = symEmpMain.Id, TargetTableSymbolId = symDeptMain.Id },
                new ForeignKeySymbol { Id = "fksym_4", ForeignKeyId = fkDeptMgr.Id, SourceTableSymbolId = symDeptMain.Id, TargetTableSymbolId = symEmpMain.Id }
            ],
            NodeSymbols = [symViewMain],
            Annotations =
            [
                new DiagramAnnotation
                {
                    Id = "ann_pdm_title",
                    Kind = DiagramAnnotationKind.TitleBlock,
                    Title = "企业核心物理模型 (PDM)",
                    Text = "版本: v1.0 | 方言: SQL Server 2022\n支持复合主键与循环外键延迟 DDL",
                    X = 1044,
                    Y = 40,
                    Width = 276,
                    Height = 104,
                    FillColor = "#F0F5FF",
                    StrokeColor = "#2F54EB"
                },
                new DiagramAnnotation
                {
                    Id = "ann_pdm_note",
                    Kind = DiagramAnnotationKind.Note,
                    Title = "架构设计说明",
                    Text = "部门与员工构成合法循环外键，\n生成 DDL 时将自动延迟外键约束。",
                    X = 1044,
                    Y = 178,
                    Width = 276,
                    Height = 108,
                    FillColor = "#FFFBE6",
                    StrokeColor = "#FAAD14"
                }
            ],
            NoteLinks =
            [
                new NoteLinkSymbol
                {
                    Id = "nlink_pdm_1",
                    SourceId = "ann_pdm_note",
                    TargetId = symEmpMain.Id,
                    Label = "循环外键说明"
                }
            ]
        };

        TableSymbol symCustSub = new() { Id = "sym_sub_cust", TableId = customersId, X = 70, Y = 90, Width = 252, Height = 160, AccentColor = "#1677FF" };
        TableSymbol symOrdSub = new() { Id = "sym_sub_ord", TableId = ordersId, X = 420, Y = 90, Width = 264, Height = 184, AccentColor = "#1677FF" };
        TableSymbol symItemsSub = new() { Id = "sym_sub_items", TableId = orderItemsId, X = 770, Y = 90, Width = 256, Height = 184, AccentColor = "#13C2C2" };

        Diagram salesSubDiagram = new()
        {
            Id = "diag_sales",
            Name = "PDM · 销售订单子主题图",
            Kind = DiagramKind.PhysicalEr,
            Description = "重复引用客户、订单与明细表，重命名表或修改列时与总图保持实时同步",
            TableSymbols = [symCustSub, symOrdSub, symItemsSub],
            ForeignKeySymbols =
            [
                new ForeignKeySymbol { Id = "fksym_sub_1", ForeignKeyId = fkOrdersCustomers.Id, SourceTableSymbolId = symOrdSub.Id, TargetTableSymbolId = symCustSub.Id },
                new ForeignKeySymbol { Id = "fksym_sub_2", ForeignKeyId = fkItemsOrders.Id, SourceTableSymbolId = symItemsSub.Id, TargetTableSymbolId = symOrdSub.Id }
            ]
        };

        // ========== 2. CDM 概念数据模型（含共享 DataItem、M:N 多对多关系与继承） ==========
        DataItem diMemberId = new() { Id = "di_member_id", DisplayName = "会员编号", Code = "MemberId", LogicalType = LogicalDataType.BigInteger, Comment = "概念主标识" };
        DataItem diMemberName = new() { Id = "di_member_name", DisplayName = "会员姓名", Code = "MemberName", LogicalType = LogicalDataType.NVarChar, Length = 80 };
        DataItem diTagId = new() { Id = "di_tag_id", DisplayName = "标签编号", Code = "TagId", LogicalType = LogicalDataType.Integer };
        DataItem diTagName = new() { Id = "di_tag_name", DisplayName = "标签名称", Code = "TagName", LogicalType = LogicalDataType.NVarChar, Length = 40 };
        DataItem diCreditLimit = new() { Id = "di_credit", DisplayName = "授信额度", Code = "CreditLimit", LogicalType = LogicalDataType.Decimal, Precision = 16, Scale = 2 };

        ConceptualEntity cdmMember = new()
        {
            Id = "cdm_member",
            DisplayName = "企业会员",
            Code = "Member",
            Comment = "概念层客户/会员超类型实体",
            Attributes =
            [
                new ConceptualAttribute { Id = "ca_1", DataItemId = diMemberId.Id, IsMandatory = true, IsPrimaryIdentifier = true },
                new ConceptualAttribute { Id = "ca_2", DataItemId = diMemberName.Id, IsMandatory = true }
            ]
        };
        ConceptualEntity cdmVipMember = new()
        {
            Id = "cdm_vip",
            DisplayName = "VIP 签约会员",
            Code = "VipMember",
            Comment = "继承自企业会员的特化子实体",
            Attributes = [new ConceptualAttribute { Id = "ca_3", DataItemId = diCreditLimit.Id, IsMandatory = true }]
        };
        ConceptualEntity cdmTag = new()
        {
            Id = "cdm_tag",
            DisplayName = "画像标签",
            Code = "CustomerTag",
            Comment = "用于多维度客户分群的概念标签实体",
            Attributes =
            [
                new ConceptualAttribute { Id = "ca_4", DataItemId = diTagId.Id, IsMandatory = true, IsPrimaryIdentifier = true },
                new ConceptualAttribute { Id = "ca_5", DataItemId = diTagName.Id, IsMandatory = true }
            ]
        };

        ConceptualRelationship cdmManyToMany = new()
        {
            Id = "cdm_rel_member_tag",
            DisplayName = "会员打标 (M:N)",
            Code = "MemberTagging",
            EntityOneId = cdmMember.Id,
            EntityTwoId = cdmTag.Id,
            OneToTwoCardinality = CardinalityKind.ZeroOrMany,
            TwoToOneCardinality = CardinalityKind.ZeroOrMany,
            OneToTwoRole = "拥有标签",
            TwoToOneRole = "标记会员",
            Comment = "多对多概念关系：执行 CDM → LDM 转换时将自动拆解为关联中间实体"
        };

        ConceptualInheritance cdmInh = new()
        {
            Id = "cdm_inh_member",
            Name = "会员等级继承",
            ParentEntityId = cdmMember.Id,
            ChildEntityIds = [cdmVipMember.Id],
            IsMutuallyExclusive = true
        };

        DiagramNodeSymbol cdmSymMember = new() { Id = "sym_cdm_member", ModelObjectId = cdmMember.Id, Kind = DiagramSymbolKind.ConceptualEntity, X = 72, Y = 64, Width = 244, Height = 136, AccentColor = "#08979C" };
        DiagramNodeSymbol cdmSymTag = new() { Id = "sym_cdm_tag", ModelObjectId = cdmTag.Id, Kind = DiagramSymbolKind.ConceptualEntity, X = 480, Y = 64, Width = 244, Height = 136, AccentColor = "#08979C" };
        DiagramNodeSymbol cdmSymInh = new() { Id = "sym_cdm_inh", ModelObjectId = cdmInh.Id, Kind = DiagramSymbolKind.InheritanceHub, X = 156, Y = 240, Width = 76, Height = 44, AccentColor = "#FA8C16" };
        DiagramNodeSymbol cdmSymVip = new() { Id = "sym_cdm_vip", ModelObjectId = cdmVipMember.Id, Kind = DiagramSymbolKind.ConceptualEntity, X = 72, Y = 326, Width = 244, Height = 116, AccentColor = "#13C2C2" };

        Diagram cdmDiagram = new()
        {
            Id = "diag_cdm",
            Name = "CDM · 概念数据模型图",
            Kind = DiagramKind.ConceptualEr,
            Description = "包含共享 DataItem、M:N 多对多关系（会员⇄标签）与泛化继承的概念数据模型",
            NodeSymbols = [cdmSymMember, cdmSymTag, cdmSymInh, cdmSymVip],
            EdgeSymbols =
            [
                new DiagramEdgeSymbol { Id = "esym_cdm_1", ModelRelationId = cdmManyToMany.Id, SourceNodeSymbolId = cdmSymMember.Id, TargetNodeSymbolId = cdmSymTag.Id, StyleKind = "CdmManyToMany", Label = "会员打标 (M:N)", SourceCardinality = "0..*", TargetCardinality = "0..*" },
                new DiagramEdgeSymbol { Id = "esym_cdm_2", ModelRelationId = cdmInh.Id, SourceNodeSymbolId = cdmSymInh.Id, TargetNodeSymbolId = cdmSymMember.Id, StyleKind = "Inheritance", Label = "泛化" },
                new DiagramEdgeSymbol { Id = "esym_cdm_3", ModelRelationId = cdmInh.Id, SourceNodeSymbolId = cdmSymVip.Id, TargetNodeSymbolId = cdmSymInh.Id, StyleKind = "InheritanceLink", Label = "" }
            ]
        };

        // ========== 3. LDM 逻辑数据模型（含独立可视化图纸） ==========
        LogicalAttribute catIdAttr = new() { Id = "lattr_cat_id", DisplayName = "分类编号", Code = "CategoryId", LogicalType = LogicalDataType.Integer, IsMandatory = true };
        LogicalAttribute catNameAttr = new() { Id = "lattr_cat_name", DisplayName = "分类名称", Code = "CategoryName", LogicalType = LogicalDataType.NVarChar, Length = 64, IsMandatory = true };
        LogicalEntity categoryEntity = new()
        {
            Id = "lent_category",
            DisplayName = "商品分类",
            Code = "ProductCategories",
            Comment = "逻辑模型中的商品类目实体",
            Attributes = [catIdAttr, catNameAttr],
            Identifiers = [new LogicalIdentifier { Id = "lid_cat_pk", Name = "PK_ProductCategories", IsPrimary = true, AttributeIds = [catIdAttr.Id] }]
        };

        LogicalAttribute prodIdAttr = new() { Id = "lattr_prod_id", DisplayName = "商品编号", Code = "ProductId", LogicalType = LogicalDataType.BigInteger, IsMandatory = true };
        LogicalAttribute prodNameAttr = new() { Id = "lattr_prod_name", DisplayName = "商品名称", Code = "ProductName", LogicalType = LogicalDataType.NVarChar, Length = 120, IsMandatory = true };
        LogicalAttribute prodPriceAttr = new() { Id = "lattr_prod_price", DisplayName = "标准单价", Code = "UnitPrice", LogicalType = LogicalDataType.Decimal, Precision = 12, Scale = 2, IsMandatory = true };
        LogicalEntity productEntity = new()
        {
            Id = "lent_product",
            DisplayName = "商品目录",
            Code = "Products",
            Comment = "逻辑模型中的核心商品实体",
            Attributes = [prodIdAttr, prodNameAttr, prodPriceAttr],
            Identifiers = [new LogicalIdentifier { Id = "lid_prod_pk", Name = "PK_Products", IsPrimary = true, AttributeIds = [prodIdAttr.Id] }]
        };

        LogicalRelationship catProdRel = new()
        {
            Id = "lrel_cat_prod",
            DisplayName = "分类包含商品",
            Code = "FK_Products_ProductCategories",
            ParentEntityId = categoryEntity.Id,
            ChildEntityId = productEntity.Id,
            ParentCardinality = CardinalityKind.ExactlyOne,
            ChildCardinality = CardinalityKind.ZeroOrMany
        };

        DiagramNodeSymbol ldmSymCat = new() { Id = "sym_ldm_cat", ModelObjectId = categoryEntity.Id, Kind = DiagramSymbolKind.LogicalEntity, X = 76, Y = 88, Width = 248, Height = 136, AccentColor = "#722ED1" };
        DiagramNodeSymbol ldmSymProd = new() { Id = "sym_ldm_prod", ModelObjectId = productEntity.Id, Kind = DiagramSymbolKind.LogicalEntity, X = 448, Y = 88, Width = 256, Height = 156, AccentColor = "#722ED1" };

        Diagram ldmDiagram = new()
        {
            Id = "diag_ldm",
            Name = "LDM · 逻辑数据模型图",
            Kind = DiagramKind.LogicalEr,
            Description = "与数据库方言解耦的逻辑 ER 视图，支持一键正向转换为物理模型",
            NodeSymbols = [ldmSymCat, ldmSymProd],
            EdgeSymbols =
            [
                new DiagramEdgeSymbol { Id = "esym_ldm_1", ModelRelationId = catProdRel.Id, SourceNodeSymbolId = ldmSymProd.Id, TargetNodeSymbolId = ldmSymCat.Id, StyleKind = "LdmRelation", Label = "分类包含商品", SourceCardinality = "0..*", TargetCardinality = "1..1" }
            ]
        };

        // ========== 4. BPM 业务流程模型（泳道 + 开始 + 流程 + 决策网关 + 资源存储 + 结束） ==========
        BpmLane laneCustomer = new() { Id = "lane_cust", Name = "客户渠道", Code = "LANE_CUST", X = 28, Y = 28, Width = 980, Height = 152, AccentColor = "#1677FF" };
        BpmLane laneOrder = new() { Id = "lane_order", Name = "订单中心", Code = "LANE_ORDER", X = 28, Y = 192, Width = 980, Height = 160, AccentColor = "#722ED1" };
        BpmLane laneWarehouse = new() { Id = "lane_wms", Name = "仓储物流", Code = "LANE_WMS", X = 28, Y = 364, Width = 980, Height = 156, AccentColor = "#13C2C2" };

        BpmNode bpmStart = new() { Id = "bpm_start", Name = "开始", Code = "START", Kind = BpmNodeKind.StartEvent, LaneId = laneCustomer.Id, Performer = "客户" };
        BpmNode bpmSubmit = new() { Id = "bpm_submit", Name = "提交销售订单", Code = "ACT_SUBMIT", Kind = BpmNodeKind.Process, LaneId = laneCustomer.Id, Performer = "客户", RelatedDataObjectId = ordersId, Description = "填写商品明细并提交订单" };
        BpmNode bpmReview = new() { Id = "bpm_review", Name = "订单风控与核价", Code = "ACT_REVIEW", Kind = BpmNodeKind.SubProcess, LaneId = laneOrder.Id, Performer = "订单审核员", RelatedDataObjectId = ordersId, Description = "校验客户授信与促销价格" };
        BpmNode bpmDecision = new() { Id = "bpm_decision", Name = "库存充足?", Code = "GW_STOCK", Kind = BpmNodeKind.Decision, LaneId = laneOrder.Id, Performer = "订单引擎", Description = "判断仓库可用库存是否满足订单明细" };
        BpmNode bpmResource = new() { Id = "bpm_resource", Name = "订单主库 (Orders)", Code = "RES_ORDERS", Kind = BpmNodeKind.Resource, LaneId = laneOrder.Id, RelatedDataObjectId = ordersId, Description = "持久化订单与明细记录" };
        BpmNode bpmShip = new() { Id = "bpm_ship", Name = "拣货出库发运", Code = "ACT_SHIP", Kind = BpmNodeKind.Process, LaneId = laneWarehouse.Id, Performer = "仓储专员", Description = "生成物流面单并出库" };
        BpmNode bpmRestock = new() { Id = "bpm_restock", Name = "触发采购补货", Code = "ACT_RESTOCK", Kind = BpmNodeKind.Process, LaneId = laneWarehouse.Id, Performer = "采购计划员", Description = "库存不足时自动创建补货单" };
        BpmNode bpmEnd = new() { Id = "bpm_end", Name = "流程完成", Code = "END", Kind = BpmNodeKind.EndEvent, LaneId = laneWarehouse.Id, Performer = "系统" };

        BpmFlow flow1 = new() { Id = "bf_1", Label = "下单", SourceNodeId = bpmStart.Id, TargetNodeId = bpmSubmit.Id };
        BpmFlow flow2 = new() { Id = "bf_2", Label = "进入审核", SourceNodeId = bpmSubmit.Id, TargetNodeId = bpmReview.Id };
        BpmFlow flow3 = new() { Id = "bf_3", Label = "核验通过", SourceNodeId = bpmReview.Id, TargetNodeId = bpmDecision.Id };
        BpmFlow flow4 = new() { Id = "bf_4", Label = "是 (库存充足)", ConditionExpression = "stock >= qty", SourceNodeId = bpmDecision.Id, TargetNodeId = bpmShip.Id };
        BpmFlow flow5 = new() { Id = "bf_5", Label = "否 (缺货)", ConditionExpression = "stock < qty", SourceNodeId = bpmDecision.Id, TargetNodeId = bpmRestock.Id };
        BpmFlow flow6 = new() { Id = "bf_6", Label = "补货到仓", SourceNodeId = bpmRestock.Id, TargetNodeId = bpmShip.Id };
        BpmFlow flow7 = new() { Id = "bf_7", Label = "签收闭环", SourceNodeId = bpmShip.Id, TargetNodeId = bpmEnd.Id };
        BpmFlow flowRes = new() { Id = "bf_res", Label = "写入订单", SourceNodeId = bpmReview.Id, TargetNodeId = bpmResource.Id, IsResourceFlow = true };

        DiagramNodeSymbol bsStart = new() { Id = "bs_start", ModelObjectId = bpmStart.Id, Kind = DiagramSymbolKind.BpmStart, X = 128, Y = 72, Width = 62, Height = 62, AccentColor = "#52C41A" };
        DiagramNodeSymbol bsSubmit = new() { Id = "bs_submit", ModelObjectId = bpmSubmit.Id, Kind = DiagramSymbolKind.BpmProcess, X = 264, Y = 68, Width = 172, Height = 68, AccentColor = "#1677FF" };
        DiagramNodeSymbol bsReview = new() { Id = "bs_review", ModelObjectId = bpmReview.Id, Kind = DiagramSymbolKind.BpmSubProcess, X = 260, Y = 236, Width = 180, Height = 72, AccentColor = "#2F54EB" };
        DiagramNodeSymbol bsDecision = new() { Id = "bs_decision", ModelObjectId = bpmDecision.Id, Kind = DiagramSymbolKind.BpmDecision, X = 528, Y = 232, Width = 124, Height = 80, AccentColor = "#FA8C16" };
        DiagramNodeSymbol bsResource = new() { Id = "bs_resource", ModelObjectId = bpmResource.Id, Kind = DiagramSymbolKind.BpmResource, X = 744, Y = 236, Width = 166, Height = 72, AccentColor = "#13C2C2" };
        DiagramNodeSymbol bsShip = new() { Id = "bs_ship", ModelObjectId = bpmShip.Id, Kind = DiagramSymbolKind.BpmProcess, X = 506, Y = 408, Width = 168, Height = 68, AccentColor = "#13C2C2" };
        DiagramNodeSymbol bsRestock = new() { Id = "bs_restock", ModelObjectId = bpmRestock.Id, Kind = DiagramSymbolKind.BpmProcess, X = 264, Y = 408, Width = 168, Height = 68, AccentColor = "#FA8C16" };
        DiagramNodeSymbol bsEnd = new() { Id = "bs_end", ModelObjectId = bpmEnd.Id, Kind = DiagramSymbolKind.BpmEnd, X = 772, Y = 410, Width = 62, Height = 62, AccentColor = "#FF4D4F" };

        Diagram bpmDiagram = new()
        {
            Id = "diag_bpm",
            Name = "BPM · 订单履约业务流程图",
            Kind = DiagramKind.BusinessProcess,
            Description = "包含多组织泳道、开始/结束事件、子流程、决策菱形网关与数据资源流的完整流程图",
            NodeSymbols = [bsStart, bsSubmit, bsReview, bsDecision, bsResource, bsShip, bsRestock, bsEnd],
            EdgeSymbols =
            [
                new DiagramEdgeSymbol { Id = "be_1", ModelRelationId = flow1.Id, SourceNodeSymbolId = bsStart.Id, TargetNodeSymbolId = bsSubmit.Id, StyleKind = "BpmFlow", Label = "下单" },
                new DiagramEdgeSymbol { Id = "be_2", ModelRelationId = flow2.Id, SourceNodeSymbolId = bsSubmit.Id, TargetNodeSymbolId = bsReview.Id, StyleKind = "BpmFlow", Label = "进入审核" },
                new DiagramEdgeSymbol { Id = "be_3", ModelRelationId = flow3.Id, SourceNodeSymbolId = bsReview.Id, TargetNodeSymbolId = bsDecision.Id, StyleKind = "BpmFlow", Label = "核验通过" },
                new DiagramEdgeSymbol { Id = "be_4", ModelRelationId = flow4.Id, SourceNodeSymbolId = bsDecision.Id, TargetNodeSymbolId = bsShip.Id, StyleKind = "BpmFlow", Label = "是 (库存充足)" },
                new DiagramEdgeSymbol { Id = "be_5", ModelRelationId = flow5.Id, SourceNodeSymbolId = bsDecision.Id, TargetNodeSymbolId = bsRestock.Id, StyleKind = "BpmFlow", Label = "否 (缺货)" },
                new DiagramEdgeSymbol { Id = "be_6", ModelRelationId = flow6.Id, SourceNodeSymbolId = bsRestock.Id, TargetNodeSymbolId = bsShip.Id, StyleKind = "BpmFlow", Label = "补货到仓" },
                new DiagramEdgeSymbol { Id = "be_7", ModelRelationId = flow7.Id, SourceNodeSymbolId = bsShip.Id, TargetNodeSymbolId = bsEnd.Id, StyleKind = "BpmFlow", Label = "签收闭环" },
                new DiagramEdgeSymbol { Id = "be_res", ModelRelationId = flowRes.Id, SourceNodeSymbolId = bsReview.Id, TargetNodeSymbolId = bsResource.Id, StyleKind = "BpmResourceFlow", Label = "写入订单" }
            ]
        };

        // ========== 5. OOM 面向对象模型（UML 类图：抽象类 + 接口 + 类 + 枚举） ==========
        OomClassifier clsBase = new()
        {
            Id = "oom_base",
            Namespace = "Enterprise.Domain",
            DisplayName = "领域基类",
            Name = "EntityBase",
            Kind = OomClassifierKind.AbstractClass,
            Comment = "所有聚合根与领域实体的抽象基类",
            Attributes = [new OomAttribute { Id = "oa_1", Name = "Id", DataType = "long" }, new OomAttribute { Id = "oa_2", Name = "CreatedAt", DataType = "DateTime" }],
            Operations = [new OomOperation { Id = "oo_1", Name = "Validate", ReturnType = "bool", IsAbstract = true }]
        };
        OomClassifier clsOrder = new()
        {
            Id = "oom_order",
            Namespace = "Enterprise.Domain",
            DisplayName = "销售订单聚合根",
            Name = "SalesOrder",
            Kind = OomClassifierKind.Class,
            SourceObjectId = ordersId,
            Comment = "映射到物理表 dbo.Orders 的领域聚合根",
            Attributes =
            [
                new OomAttribute { Id = "oa_3", Name = "TenantId", DataType = "int" },
                new OomAttribute { Id = "oa_4", Name = "TotalAmount", DataType = "decimal" },
                new OomAttribute { Id = "oa_5", Name = "Status", DataType = "OrderStatus" }
            ],
            Operations =
            [
                new OomOperation { Id = "oo_2", Name = "AddItem", ReturnType = "void", ParametersSignature = "string skuCode, int qty" },
                new OomOperation { Id = "oo_3", Name = "CalculateTotal", ReturnType = "decimal" }
            ]
        };
        OomClassifier clsRepo = new()
        {
            Id = "oom_repo",
            Namespace = "Enterprise.Domain",
            DisplayName = "订单仓储接口",
            Name = "IOrderRepository",
            Kind = OomClassifierKind.Interface,
            Comment = "定义订单聚合持久化契约",
            Operations =
            [
                new OomOperation { Id = "oo_4", Name = "FindByIdAsync", ReturnType = "SalesOrder?", ParametersSignature = "long orderId" },
                new OomOperation { Id = "oo_5", Name = "SaveAsync", ReturnType = "Task", ParametersSignature = "SalesOrder order" }
            ]
        };
        OomClassifier clsStatus = new()
        {
            Id = "oom_status",
            Namespace = "Enterprise.Domain",
            DisplayName = "订单状态枚举",
            Name = "OrderStatus",
            Kind = OomClassifierKind.Enum,
            Comment = "订单生命周期状态",
            Attributes =
            [
                new OomAttribute { Id = "oa_6", Name = "Draft", DataType = "int" },
                new OomAttribute { Id = "oa_7", Name = "Confirmed", DataType = "int" },
                new OomAttribute { Id = "oa_8", Name = "Shipped", DataType = "int" }
            ]
        };

        OomRelationship oomInh = new() { Id = "or_1", Name = "extends", SourceClassifierId = clsOrder.Id, TargetClassifierId = clsBase.Id, Kind = OomRelationKind.Inheritance };
        OomRelationship oomDep = new() { Id = "or_2", Name = "persists", SourceClassifierId = clsRepo.Id, TargetClassifierId = clsOrder.Id, Kind = OomRelationKind.Dependency, TargetMultiplicity = "0..*" };
        OomRelationship oomAssoc = new() { Id = "or_3", Name = "status", SourceClassifierId = clsOrder.Id, TargetClassifierId = clsStatus.Id, Kind = OomRelationKind.Association, SourceMultiplicity = "1", TargetMultiplicity = "1" };

        DiagramNodeSymbol osBase = new() { Id = "os_base", ModelObjectId = clsBase.Id, Kind = DiagramSymbolKind.UmlClassifier, X = 72, Y = 52, Width = 256, Height = 152, AccentColor = "#722ED1" };
        DiagramNodeSymbol osOrder = new() { Id = "os_order", ModelObjectId = clsOrder.Id, Kind = DiagramSymbolKind.UmlClassifier, X = 72, Y = 264, Width = 276, Height = 192, AccentColor = "#2F54EB" };
        DiagramNodeSymbol osRepo = new() { Id = "os_repo", ModelObjectId = clsRepo.Id, Kind = DiagramSymbolKind.UmlClassifier, X = 448, Y = 264, Width = 286, Height = 148, AccentColor = "#13C2C2" };
        DiagramNodeSymbol osStatus = new() { Id = "os_status", ModelObjectId = clsStatus.Id, Kind = DiagramSymbolKind.UmlClassifier, X = 448, Y = 52, Width = 224, Height = 148, AccentColor = "#FA8C16" };

        Diagram oomDiagram = new()
        {
            Id = "diag_oom",
            Name = "OOM · 领域模型 UML 类图",
            Kind = DiagramKind.UmlClass,
            Description = "支持类/抽象类/接口/枚举三段式渲染及 C#/Java/TypeScript 一键代码生成",
            NodeSymbols = [osBase, osOrder, osRepo, osStatus],
            EdgeSymbols =
            [
                new DiagramEdgeSymbol { Id = "oe_1", ModelRelationId = oomInh.Id, SourceNodeSymbolId = osOrder.Id, TargetNodeSymbolId = osBase.Id, StyleKind = "UmlInheritance", Label = "extends" },
                new DiagramEdgeSymbol { Id = "oe_2", ModelRelationId = oomDep.Id, SourceNodeSymbolId = osRepo.Id, TargetNodeSymbolId = osOrder.Id, StyleKind = "UmlDependency", Label = "persists", TargetCardinality = "0..*" },
                new DiagramEdgeSymbol { Id = "oe_3", ModelRelationId = oomAssoc.Id, SourceNodeSymbolId = osOrder.Id, TargetNodeSymbolId = osStatus.Id, StyleKind = "UmlAssociation", Label = "status", SourceCardinality = "1", TargetCardinality = "1" }
            ]
        };

        // ========== 6. PRJ 多模型项目依赖图 ==========
        ProjectDocumentItem prjCdm = new() { Id = "pdoc_cdm", Name = "概念模型 (project.cdm)", Location = "models/project.cdm", Kind = ModelKind.Conceptual };
        ProjectDocumentItem prjLdm = new() { Id = "pdoc_ldm", Name = "逻辑模型 (project.ldm)", Location = "models/project.ldm", Kind = ModelKind.Logical };
        ProjectDocumentItem prjPdm = new() { Id = "pdoc_pdm", Name = "物理模型 (project.pdm)", Location = "models/project.pdm", Kind = ModelKind.Physical };
        ProjectDocumentItem prjBpm = new() { Id = "pdoc_bpm", Name = "业务流程 (order.bpm)", Location = "models/order.bpm", Kind = ModelKind.BusinessProcess };
        ProjectDocumentItem prjOom = new() { Id = "pdoc_oom", Name = "领域类图 (domain.oom)", Location = "models/domain.oom", Kind = ModelKind.ObjectOriented };

        ProjectDependencyLink pdep1 = new() { Id = "pdep_1", SourceDocumentId = prjCdm.Id, TargetDocumentId = prjLdm.Id, DependencyType = "CDM → LDM 转换" };
        ProjectDependencyLink pdep2 = new() { Id = "pdep_2", SourceDocumentId = prjLdm.Id, TargetDocumentId = prjPdm.Id, DependencyType = "LDM → PDM 生成" };
        ProjectDependencyLink pdep3 = new() { Id = "pdep_3", SourceDocumentId = prjPdm.Id, TargetDocumentId = prjOom.Id, DependencyType = "PDM → OOM 映射" };
        ProjectDependencyLink pdep4 = new() { Id = "pdep_4", SourceDocumentId = prjBpm.Id, TargetDocumentId = prjPdm.Id, DependencyType = "流程读写表" };

        DiagramNodeSymbol psCdm = new() { Id = "ps_cdm", ModelObjectId = prjCdm.Id, Kind = DiagramSymbolKind.ProjectDocument, X = 60, Y = 80, Width = 228, Height = 96, AccentColor = "#08979C" };
        DiagramNodeSymbol psLdm = new() { Id = "ps_ldm", ModelObjectId = prjLdm.Id, Kind = DiagramSymbolKind.ProjectDocument, X = 360, Y = 80, Width = 228, Height = 96, AccentColor = "#722ED1" };
        DiagramNodeSymbol psPdm = new() { Id = "ps_pdm", ModelObjectId = prjPdm.Id, Kind = DiagramSymbolKind.ProjectDocument, X = 660, Y = 80, Width = 228, Height = 96, AccentColor = "#1677FF" };
        DiagramNodeSymbol psBpm = new() { Id = "ps_bpm", ModelObjectId = prjBpm.Id, Kind = DiagramSymbolKind.ProjectDocument, X = 360, Y = 264, Width = 228, Height = 96, AccentColor = "#FA8C16" };
        DiagramNodeSymbol psOom = new() { Id = "ps_oom", ModelObjectId = prjOom.Id, Kind = DiagramSymbolKind.ProjectDocument, X = 660, Y = 264, Width = 228, Height = 96, AccentColor = "#2F54EB" };

        Diagram prjDiagram = new()
        {
            Id = "diag_prj",
            Name = "PRJ · 多模型项目依赖图",
            Kind = DiagramKind.ProjectDependency,
            Description = "展示 CDM → LDM → PDM → OOM 与 BPM 业务流程之间的多模型项目血缘依赖",
            NodeSymbols = [psCdm, psLdm, psPdm, psBpm, psOom],
            EdgeSymbols =
            [
                new DiagramEdgeSymbol { Id = "pe_1", ModelRelationId = pdep1.Id, SourceNodeSymbolId = psCdm.Id, TargetNodeSymbolId = psLdm.Id, StyleKind = "ProjectDependency", Label = pdep1.DependencyType },
                new DiagramEdgeSymbol { Id = "pe_2", ModelRelationId = pdep2.Id, SourceNodeSymbolId = psLdm.Id, TargetNodeSymbolId = psPdm.Id, StyleKind = "ProjectDependency", Label = pdep2.DependencyType },
                new DiagramEdgeSymbol { Id = "pe_3", ModelRelationId = pdep3.Id, SourceNodeSymbolId = psPdm.Id, TargetNodeSymbolId = psOom.Id, StyleKind = "ProjectDependency", Label = pdep3.DependencyType },
                new DiagramEdgeSymbol { Id = "pe_4", ModelRelationId = pdep4.Id, SourceNodeSymbolId = psBpm.Id, TargetNodeSymbolId = psPdm.Id, StyleKind = "ProjectDependency", Label = pdep4.DependencyType }
            ]
        };

        // ========== 7. XSM XML Schema 模型 + EAM 企业架构 + RQM 需求矩阵 + DBMS 配置 ==========
        XsmItem xsmRoot = new() { Id = "xsm_order_doc", Name = "SalesOrderMessage", Kind = XsmNodeKind.Element, DataType = "SalesOrderType", Comment = "订单同步报文根元素" };
        XsmItem xsmType = new() { Id = "xsm_order_type", Name = "SalesOrderType", Kind = XsmNodeKind.ComplexType, DataType = "xs:complexType", Comment = "订单主数据复合类型" };
        XsmItem xsmOrderId = new() { Id = "xsm_f_id", Name = "OrderId", Kind = XsmNodeKind.Element, DataType = "xs:long", ParentId = xsmType.Id, MinOccurs = "1", MaxOccurs = "1" };
        XsmItem xsmTotal = new() { Id = "xsm_f_total", Name = "TotalAmount", Kind = XsmNodeKind.Element, DataType = "xs:decimal", ParentId = xsmType.Id, MinOccurs = "1", MaxOccurs = "1" };
        XsmItem xsmTenantAttr = new() { Id = "xsm_a_tenant", Name = "tenantId", Kind = XsmNodeKind.Attribute, DataType = "xs:int", ParentId = xsmType.Id, MinOccurs = "1" };

        DiagramNodeSymbol xsmSymRoot = new() { Id = "xs_root", ModelObjectId = xsmRoot.Id, Kind = DiagramSymbolKind.XsmElement, X = 72, Y = 88, Width = 224, Height = 88, AccentColor = "#1677FF" };
        DiagramNodeSymbol xsmSymType = new() { Id = "xs_type", ModelObjectId = xsmType.Id, Kind = DiagramSymbolKind.XsmComplexType, X = 390, Y = 88, Width = 248, Height = 128, AccentColor = "#722ED1" };
        Diagram xsmDiagram = new()
        {
            Id = "diag_xsm",
            Name = "XSM · 订单报文 XML Schema",
            Kind = DiagramKind.XmlSchema,
            Description = "可视化设计 W3C XML Schema 元素与复合类型，支持一键生成标准 .xsd 文件",
            NodeSymbols = [xsmSymRoot, xsmSymType],
            EdgeSymbols =
            [
                new DiagramEdgeSymbol { Id = "xe_1", ModelRelationId = "xrel_1", SourceNodeSymbolId = xsmSymRoot.Id, TargetNodeSymbolId = xsmSymType.Id, StyleKind = "UmlDependency", Label = "type" }
            ]
        };

        EamNode eamBiz = new() { Id = "eam_biz_order", Name = "全渠道订单履约能力", Code = "CAP_ORDER", Layer = EamLayerKind.Business, Stereotype = "业务能力", Description = "支撑 B2B/B2C 统一接单与履约" };
        EamNode eamApp = new() { Id = "eam_app_oms", Name = "订单中心微服务 (OMS)", Code = "APP_OMS", Layer = EamLayerKind.Application, Stereotype = "微服务", Description = "负责订单状态机、拆单与核价" };
        EamNode eamData = new() { Id = "eam_data_db", Name = "订单交易主库 (SQL Server)", Code = "DATA_ORDERS", Layer = EamLayerKind.Data, Stereotype = "关系数据库", Description = "持久化 Customers/Orders/OrderItems" };
        EamNode eamTech = new() { Id = "eam_tech_k8s", Name = "容器云集群 (Kubernetes)", Code = "TECH_K8S", Layer = EamLayerKind.Technology, Stereotype = "基础设施", Description = "多活高可用运行底座" };

        EamLink eamLink1 = new() { Id = "el_1", Name = "承载实现", LinkType = "Realizes", SourceNodeId = eamApp.Id, TargetNodeId = eamBiz.Id };
        EamLink eamLink2 = new() { Id = "el_2", Name = "读写存储", LinkType = "Uses", SourceNodeId = eamApp.Id, TargetNodeId = eamData.Id };
        EamLink eamLink3 = new() { Id = "el_3", Name = "部署运行于", LinkType = "Hosts", SourceNodeId = eamApp.Id, TargetNodeId = eamTech.Id };

        DiagramNodeSymbol esBiz = new() { Id = "es_biz", ModelObjectId = eamBiz.Id, Kind = DiagramSymbolKind.EamNode, X = 280, Y = 44, Width = 264, Height = 88, AccentColor = "#FA8C16" };
        DiagramNodeSymbol esApp = new() { Id = "es_app", ModelObjectId = eamApp.Id, Kind = DiagramSymbolKind.EamNode, X = 280, Y = 178, Width = 264, Height = 88, AccentColor = "#1677FF" };
        DiagramNodeSymbol esData = new() { Id = "es_data", ModelObjectId = eamData.Id, Kind = DiagramSymbolKind.EamNode, X = 96, Y = 324, Width = 264, Height = 88, AccentColor = "#13C2C2" };
        DiagramNodeSymbol esTech = new() { Id = "es_tech", ModelObjectId = eamTech.Id, Kind = DiagramSymbolKind.EamNode, X = 468, Y = 324, Width = 264, Height = 88, AccentColor = "#52C41A" };

        Diagram eamDiagram = new()
        {
            Id = "diag_eam",
            Name = "EAM · 企业架构蓝图",
            Kind = DiagramKind.EnterpriseArchitecture,
            Description = "覆盖业务层、应用层、数据层与技术层的四层企业架构全景视图",
            NodeSymbols = [esBiz, esApp, esData, esTech],
            EdgeSymbols =
            [
                new DiagramEdgeSymbol { Id = "ee_1", ModelRelationId = eamLink1.Id, SourceNodeSymbolId = esApp.Id, TargetNodeSymbolId = esBiz.Id, StyleKind = "EamLink", Label = "承载实现" },
                new DiagramEdgeSymbol { Id = "ee_2", ModelRelationId = eamLink2.Id, SourceNodeSymbolId = esApp.Id, TargetNodeSymbolId = esData.Id, StyleKind = "EamLink", Label = "读写存储" },
                new DiagramEdgeSymbol { Id = "ee_3", ModelRelationId = eamLink3.Id, SourceNodeSymbolId = esApp.Id, TargetNodeSymbolId = esTech.Id, StyleKind = "EamLink", Label = "部署运行于" }
            ]
        };

        List<RequirementItem> requirements =
        [
            new RequirementItem { Id = "req_1", Code = "REQ-001", Title = "多租户订单复合主键隔离", Description = "所有订单与明细记录必须携带 TenantId 实现租户级隔离与级联删除。", Priority = "高", Status = "已实现", Owner = "数据架构组", LinkedModelObjectId = ordersId },
            new RequirementItem { Id = "req_2", Code = "REQ-002", Title = "会员与画像标签多对多解耦", Description = "概念模型支持 M:N 关系，转换至逻辑层时自动生成中间关联实体。", Priority = "高", Status = "已评审", Owner = "业务分析组", LinkedModelObjectId = cdmManyToMany.Id },
            new RequirementItem { Id = "req_3", Code = "REQ-003", Title = "库存不足自动触发补货流程", Description = "订单履约 BPM 决策网关在库存不足分支自动触发采购补货节点。", Priority = "中", Status = "已实现", Owner = "供应链团队", LinkedModelObjectId = bpmDecision.Id }
        ];

        DbmsProfile defaultSqlServerProfile = new()
        {
            Id = "dbms_mssql_2022",
            Name = "企业 SQL Server 2022 标准规范 (.xdb)",
            Dialect = DatabaseDialectKind.SqlServer,
            PrimaryKeyNameTemplate = "PK_{Table}",
            ForeignKeyNameTemplate = "FK_{Child}_{Parent}",
            TypeMappings =
            [
                new DbmsTypeMappingRule { LogicalType = LogicalDataType.BigInteger, PhysicalTypeTemplate = "BIGINT" },
                new DbmsTypeMappingRule { LogicalType = LogicalDataType.NVarChar, PhysicalTypeTemplate = "NVARCHAR({Length})" },
                new DbmsTypeMappingRule { LogicalType = LogicalDataType.Decimal, PhysicalTypeTemplate = "DECIMAL({Precision},{Scale})" },
                new DbmsTypeMappingRule { LogicalType = LogicalDataType.DateTime, PhysicalTypeTemplate = "DATETIME2(3)" }
            ]
        };

        return new ModelDocument
        {
            SchemaVersion = ModelDocument.CurrentSchemaVersion,
            Id = "doc_enterprise_sample",
            DisplayName = "企业全模型架构工程",
            Kind = ModelKind.Physical,
            TargetDialect = DatabaseDialectKind.SqlServer,
            TargetDialectVersion = "2022",
            Schemas = ["dbo"],
            Tables = [customers, orders, orderItems, departments, employees],
            ForeignKeys = [fkOrdersCustomers, fkItemsOrders, fkEmpDept, fkDeptMgr],
            Views = [activeOrdersView],
            Triggers = [orderAuditTrigger],
            StoredProcedures = [calcOrderProc],
            Sequences = [new DatabaseSequence { Id = "seq_orders", Schema = "dbo", Name = "SEQ_Orders_OrderId", StartWith = 100001, IncrementBy = 1, Comment = "全局销售订单号序列" }],
            DataItems = [diMemberId, diMemberName, diTagId, diTagName, diCreditLimit],
            ConceptualEntities = [cdmMember, cdmVipMember, cdmTag],
            ConceptualRelationships = [cdmManyToMany],
            ConceptualInheritances = [cdmInh],
            LogicalEntities = [categoryEntity, productEntity],
            LogicalRelationships = [catProdRel],
            BpmLanes = [laneCustomer, laneOrder, laneWarehouse],
            BpmNodes = [bpmStart, bpmSubmit, bpmReview, bpmDecision, bpmResource, bpmShip, bpmRestock, bpmEnd],
            BpmFlows = [flow1, flow2, flow3, flow4, flow5, flow6, flow7, flowRes],
            OomClassifiers = [clsBase, clsOrder, clsRepo, clsStatus],
            OomRelationships = [oomInh, oomDep, oomAssoc],
            ProjectDocuments = [prjCdm, prjLdm, prjPdm, prjBpm, prjOom],
            ProjectDependencies = [pdep1, pdep2, pdep3, pdep4],
            XsmItems = [xsmRoot, xsmType, xsmOrderId, xsmTotal, xsmTenantAttr],
            Requirements = requirements,
            EamNodes = [eamBiz, eamApp, eamData, eamTech],
            EamLinks = [eamLink1, eamLink2, eamLink3],
            DbmsProfiles = [defaultSqlServerProfile],
            GlossaryTerms =
            [
                new GlossaryTerm { Id = "glm_1", Name = "客户", StandardCode = "Customer", Category = "主数据", Definition = "企业签约购买方主体" },
                new GlossaryTerm { Id = "glm_2", Name = "订单", StandardCode = "Order", Category = "交易", Definition = "客户提交的销售履约单据" },
                new GlossaryTerm { Id = "glm_3", Name = "编号", StandardCode = "Id", Category = "通用", Definition = "系统唯一标识后缀" },
                new GlossaryTerm { Id = "glm_4", Name = "金额", StandardCode = "Amount", Category = "财务", Definition = "含税或不含税货币数值" }
            ],
            MetamodelExtensions =
            [
                new MetamodelExtension { Id = "xem_1", Name = "企业数据治理扩展 (.xem)", TargetMetaclass = "Table", Stereotype = "«CoreData»", AttributeName = "DataClassification", DefaultValue = "Confidential", Description = "数据安全分级与归档策略扩展" }
            ],
            CustomTemplates =
            [
                new CustomTemplateDef
                {
                    Id = "gtl_1",
                    Name = "GTL 示例：表清单与列字典生成器",
                    OutputExtension = ".md",
                    TemplateBody = "# %ModelName% (%Dialect% %DialectVersion%)\n\n.foreach_item(Tables)\n## 表 %QualifiedCode% (%Name%)\n.foreach_item(Columns)- `%ColCode%` : %DataType% (%Nullable%) %IsPk%\n.next()\n.next()"
                }
            ],
            DmmNodes =
            [
                new DmmNode { Id = "dmm_src", Name = "ODS 订单源库", NodeKind = "Source", TransformationRule = "CDC 增量抽取 dbo.Orders" },
                new DmmNode { Id = "dmm_tr", Name = "清洗与汇率折算", NodeKind = "Transform", TransformationRule = "去重并统一折算本位币" },
                new DmmNode { Id = "dmm_tgt", Name = "DWD 订单宽表", NodeKind = "Target", TransformationRule = "按日分区写入数仓" }
            ],
            Diagrams = [mainPdmDiagram, salesSubDiagram, cdmDiagram, ldmDiagram, bpmDiagram, oomDiagram, xsmDiagram, eamDiagram, prjDiagram]
        };
    }

    /// <summary>
    /// 创建一个干净的空白多模型文档，支持按需新建 PDM、CDM、LDM、BPM 或 OOM 图纸。
    /// </summary>
    /// <param name="dialect">初始目标数据库方言。</param>
    /// <returns>包含默认物理空白图纸的新文档。</returns>
    public static ModelDocument CreateBlankDocument(DatabaseDialectKind dialect = DatabaseDialectKind.SqlServer)
    {
        string defaultSchema = DatabaseDialectDefaults.Schema(dialect);

        return new ModelDocument
        {
            SchemaVersion = ModelDocument.CurrentSchemaVersion,
            Id = Guid.NewGuid().ToString("N"),
            DisplayName = "新建多模型工程",
            Kind = ModelKind.Physical,
            TargetDialect = dialect,
            TargetDialectVersion = DatabaseDialectDefaults.Version(dialect),
            Schemas = string.IsNullOrWhiteSpace(defaultSchema) ? [] : [defaultSchema],
            Diagrams =
            [
                new Diagram
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = "PDM · 主物理图纸",
                    Kind = DiagramKind.PhysicalEr,
                    Description = "默认空白物理图纸"
                }
            ]
        };
    }
}
