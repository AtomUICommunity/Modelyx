namespace Modeling.ModelXml.Samples;

/// <summary>
/// 提供符合 XML 结构的内置测试样例，便于在桌面端与 WASM 端一键验证两遍解析及诊断报告能力。
/// </summary>
public static class PdmSampleLibrary
{
    /// <summary>
    /// 获取标准 PDM XML 样例（包含 PhysicalDomain、复合键、外键列配对、物理图纸与图形符号）。
    /// </summary>
    /// <returns>完整的 PDM XML 文本。</returns>
    public static string GetStandardProjectPdmXml()
    {
        return """
            <?xml version="1.0" encoding="UTF-8"?>
            <Model xmlns:a="attribute" xmlns:c="collection" xmlns:o="object">
              <o:RootObject Id="o1">
                <c:Children>
                  <o:Model Id="o2">
                    <a:ObjectID>PDM-SAMPLE-PROJECT-001</a:ObjectID>
                    <a:Name>示例项目物理模型</a:Name>
                    <a:Code>PROJECT_PDM</a:Code>
                    <c:Domains>
                      <o:PhysicalDomain Id="dom1">
                        <a:ObjectID>DOM-CODE-001</a:ObjectID>
                        <a:Name>标准编码域</a:Name>
                        <a:Code>DOM_CODE</a:Code>
                        <a:DataType>varchar(40)</a:DataType>
                        <a:Length>40</a:Length>
                      </o:PhysicalDomain>
                    </c:Domains>
                    <c:Tables>
                      <o:Table Id="t1">
                        <a:ObjectID>TBL-PROJECT-001</a:ObjectID>
                        <a:Name>项目主表</a:Name>
                        <a:Code>PROJECT</a:Code>
                        <a:Comment>示例工程的项目主表</a:Comment>
                        <c:Columns>
                          <o:Column Id="c1">
                            <a:ObjectID>COL-PRJ-ID</a:ObjectID>
                            <a:Name>项目编号</a:Name>
                            <a:Code>PRJ_ID</a:Code>
                            <a:DataType>int</a:DataType>
                            <a:Column.Mandatory>1</a:Column.Mandatory>
                          </o:Column>
                          <o:Column Id="c2">
                            <a:ObjectID>COL-PRJ-CODE</a:ObjectID>
                            <a:Name>项目代码</a:Name>
                            <a:Code>PRJ_CODE</a:Code>
                            <a:Column.Mandatory>1</a:Column.Mandatory>
                            <c:Domain>
                              <o:PhysicalDomain Ref="dom1" />
                            </c:Domain>
                          </o:Column>
                          <o:Column Id="c3">
                            <a:ObjectID>COL-PRJ-BUDGET</a:ObjectID>
                            <a:Name>项目预算</a:Name>
                            <a:Code>BUDGET</a:Code>
                            <a:DataType>numeric(16,2)</a:DataType>
                          </o:Column>
                        </c:Columns>
                        <c:Keys>
                          <o:Key Id="k1">
                            <a:Name>PK_PROJECT</a:Name>
                            <a:Code>PK_PROJECT</a:Code>
                            <c:Key.Columns>
                              <o:Column Ref="c1" />
                            </c:Key.Columns>
                          </o:Key>
                        </c:Keys>
                        <c:PrimaryKey>
                          <o:Key Ref="k1" />
                        </c:PrimaryKey>
                      </o:Table>
                      <o:Table Id="t2">
                        <a:ObjectID>TBL-TASK-002</a:ObjectID>
                        <a:Name>项目任务表</a:Name>
                        <a:Code>PROJECT_TASK</a:Code>
                        <a:Comment>归属于项目的执行任务清单</a:Comment>
                        <c:Columns>
                          <o:Column Id="c4">
                            <a:ObjectID>COL-TASK-ID</a:ObjectID>
                            <a:Name>任务编号</a:Name>
                            <a:Code>TASK_ID</a:Code>
                            <a:DataType>int</a:DataType>
                            <a:Column.Mandatory>1</a:Column.Mandatory>
                          </o:Column>
                          <o:Column Id="c5">
                            <a:ObjectID>COL-TASK-PRJ</a:ObjectID>
                            <a:Name>所属项目</a:Name>
                            <a:Code>PRJ_ID</a:Code>
                            <a:DataType>int</a:DataType>
                            <a:Column.Mandatory>1</a:Column.Mandatory>
                          </o:Column>
                          <o:Column Id="c6">
                            <a:ObjectID>COL-TASK-NAME</a:ObjectID>
                            <a:Name>任务标题</a:Name>
                            <a:Code>TASK_NAME</a:Code>
                            <a:DataType>nvarchar(120)</a:DataType>
                            <a:Column.Mandatory>1</a:Column.Mandatory>
                          </o:Column>
                        </c:Columns>
                        <c:Keys>
                          <o:Key Id="k2">
                            <a:Name>PK_PROJECT_TASK</a:Name>
                            <a:Code>PK_PROJECT_TASK</a:Code>
                            <c:Key.Columns>
                              <o:Column Ref="c4" />
                            </c:Key.Columns>
                          </o:Key>
                        </c:Keys>
                        <c:PrimaryKey>
                          <o:Key Ref="k2" />
                        </c:PrimaryKey>
                      </o:Table>
                    </c:Tables>
                    <c:References>
                      <o:Reference Id="r1">
                        <a:ObjectID>REF-TASK-PRJ</a:ObjectID>
                        <a:Name>任务归属项目</a:Name>
                        <a:Code>FK_PROJECT_TASK_PROJECT</a:Code>
                        <a:UpdateConstraint>1</a:UpdateConstraint>
                        <a:DeleteConstraint>2</a:DeleteConstraint>
                        <c:ParentTable>
                          <o:Table Ref="t1" />
                        </c:ParentTable>
                        <c:ChildTable>
                          <o:Table Ref="t2" />
                        </c:ChildTable>
                        <c:ParentKey>
                          <o:Key Ref="k1" />
                        </c:ParentKey>
                        <c:Joins>
                          <o:ReferenceJoin Id="rj1">
                            <c:Object1>
                              <o:Column Ref="c1" />
                            </c:Object1>
                            <c:Object2>
                              <o:Column Ref="c5" />
                            </c:Object2>
                          </o:ReferenceJoin>
                        </c:Joins>
                      </o:Reference>
                    </c:References>
                    <c:PhysicalDiagrams>
                      <o:PhysicalDiagram Id="d1">
                        <a:Name>PDM 导入主物理图</a:Name>
                        <c:Symbols>
                          <o:TableSymbol Id="ts1">
                            <a:Rect>((-14000,4000),(-6000,9000))</a:Rect>
                            <c:Object>
                              <o:Table Ref="t1" />
                            </c:Object>
                          </o:TableSymbol>
                          <o:TableSymbol Id="ts2">
                            <a:Rect>((-2000,4000),(6000,9000))</a:Rect>
                            <c:Object>
                              <o:Table Ref="t2" />
                            </c:Object>
                          </o:TableSymbol>
                          <o:ReferenceSymbol Id="rs1">
                            <c:SourceSymbol>
                              <o:TableSymbol Ref="ts2" />
                            </c:SourceSymbol>
                            <c:DestinationSymbol>
                              <o:TableSymbol Ref="ts1" />
                            </c:DestinationSymbol>
                            <c:Object>
                              <o:Reference Ref="r1" />
                            </c:Object>
                          </o:ReferenceSymbol>
                        </c:Symbols>
                      </o:PhysicalDiagram>
                    </c:PhysicalDiagrams>
                  </o:Model>
                </c:Children>
              </o:RootObject>
            </Model>
            """;
    }

    /// <summary>
    /// 获取标准 CDM 概念数据模型 XML 样例（包含 DataItem、Entity、Identifier 与 M:N 多对多关系）。
    /// </summary>
    /// <returns>完整的 CDM XML 文本。</returns>
    public static string GetStandardCdmXml()
    {
        return """
            <?xml version="1.0" encoding="UTF-8"?>
            <Model xmlns:a="attribute" xmlns:c="collection" xmlns:o="object">
              <o:RootObject Id="o1">
                <c:Children>
                  <o:Model Id="o2">
                    <a:ObjectID>CDM-SAMPLE-001</a:ObjectID>
                    <a:Name>概念模型样例</a:Name>
                    <c:DataItems>
                      <o:DataItem Id="di1"><a:Name>课程编号</a:Name><a:Code>COURSE_ID</a:Code><a:DataType>I</a:DataType></o:DataItem>
                      <o:DataItem Id="di2"><a:Name>课程名称</a:Name><a:Code>COURSE_NAME</a:Code><a:DataType>VA80</a:DataType><a:Length>80</a:Length></o:DataItem>
                      <o:DataItem Id="di3"><a:Name>学生编号</a:Name><a:Code>STUDENT_ID</a:Code><a:DataType>I</a:DataType></o:DataItem>
                      <o:DataItem Id="di4"><a:Name>学生姓名</a:Name><a:Code>STUDENT_NAME</a:Code><a:DataType>VA60</a:DataType><a:Length>60</a:Length></o:DataItem>
                    </c:DataItems>
                    <c:Entities>
                      <o:Entity Id="e1">
                        <a:Name>课程</a:Name><a:Code>COURSE</a:Code>
                        <c:Attributes>
                          <o:EntityAttribute Id="ea1"><a:BaseAttribute.Mandatory>1</a:BaseAttribute.Mandatory><c:DataItem><o:DataItem Ref="di1" /></c:DataItem></o:EntityAttribute>
                          <o:EntityAttribute Id="ea2"><a:BaseAttribute.Mandatory>1</a:BaseAttribute.Mandatory><c:DataItem><o:DataItem Ref="di2" /></c:DataItem></o:EntityAttribute>
                        </c:Attributes>
                        <c:Identifiers><o:Identifier Id="id1"><a:Name>PK_COURSE</a:Name><c:Identifier.Attributes><o:EntityAttribute Ref="ea1" /></c:Identifier.Attributes></o:Identifier></c:Identifiers>
                        <c:PrimaryIdentifier><o:Identifier Ref="id1" /></c:PrimaryIdentifier>
                      </o:Entity>
                      <o:Entity Id="e2">
                        <a:Name>学生</a:Name><a:Code>STUDENT</a:Code>
                        <c:Attributes>
                          <o:EntityAttribute Id="ea3"><a:BaseAttribute.Mandatory>1</a:BaseAttribute.Mandatory><c:DataItem><o:DataItem Ref="di3" /></c:DataItem></o:EntityAttribute>
                          <o:EntityAttribute Id="ea4"><a:BaseAttribute.Mandatory>1</a:BaseAttribute.Mandatory><c:DataItem><o:DataItem Ref="di4" /></c:DataItem></o:EntityAttribute>
                        </c:Attributes>
                        <c:Identifiers><o:Identifier Id="id2"><a:Name>PK_STUDENT</a:Name><c:Identifier.Attributes><o:EntityAttribute Ref="ea3" /></c:Identifier.Attributes></o:Identifier></c:Identifiers>
                        <c:PrimaryIdentifier><o:Identifier Ref="id2" /></c:PrimaryIdentifier>
                      </o:Entity>
                    </c:Entities>
                    <c:Relationships>
                      <o:Relationship Id="rel1">
                        <a:Name>选课关系</a:Name><a:Code>ENROLLMENT</a:Code>
                        <a:Entity1ToEntity2RoleCardinality>0,n</a:Entity1ToEntity2RoleCardinality>
                        <a:Entity2ToEntity1RoleCardinality>0,n</a:Entity2ToEntity1RoleCardinality>
                        <c:Object1><o:Entity Ref="e1" /></c:Object1>
                        <c:Object2><o:Entity Ref="e2" /></c:Object2>
                      </o:Relationship>
                    </c:Relationships>
                    <c:ConceptualDiagrams><o:ConceptualDiagram Id="cd1"><a:Name>选课概念图</a:Name></o:ConceptualDiagram></c:ConceptualDiagrams>
                  </o:Model>
                </c:Children>
              </o:RootObject>
            </Model>
            """;
    }

    /// <summary>
    /// 获取标准 PRJ 多模型项目依赖 XML 样例。
    /// </summary>
    /// <returns>完整的 PRJ XML 文本。</returns>
    public static string GetStandardPrjXml()
    {
        return """
            <?xml version="1.0" encoding="UTF-8"?>
            <Model xmlns:a="attribute" xmlns:c="collection" xmlns:o="object">
              <o:RootObject Id="o1">
                <c:Children>
                  <o:Project Id="p1">
                    <a:ObjectID>PRJ-SAMPLE-001</a:ObjectID>
                    <a:Name>企业数据治理项目</a:Name>
                    <c:ModelsAndFiles>
                      <o:ModelDocument Id="md1"><a:Name>概念模型</a:Name><a:Location>project.cdm</a:Location><a:Extension>cdm</a:Extension></o:ModelDocument>
                      <o:ModelDocument Id="md2"><a:Name>逻辑模型</a:Name><a:Location>project.ldm</a:Location><a:Extension>ldm</a:Extension></o:ModelDocument>
                      <o:ModelDocument Id="md3"><a:Name>物理模型</a:Name><a:Location>project.pdm</a:Location><a:Extension>pdm</a:Extension></o:ModelDocument>
                    </c:ModelsAndFiles>
                    <c:DependencyLinks>
                      <o:DependencyLink Id="dl1"><a:DependencyLink.Type>正向生成 LDM</a:DependencyLink.Type><c:InfluentObjects><o:ModelDocument Ref="md1" /></c:InfluentObjects><c:DependentObjects><o:ModelDocument Ref="md2" /></c:DependentObjects></o:DependencyLink>
                      <o:DependencyLink Id="dl2"><a:DependencyLink.Type>正向生成 PDM</a:DependencyLink.Type><c:InfluentObjects><o:ModelDocument Ref="md2" /></c:InfluentObjects><c:DependentObjects><o:ModelDocument Ref="md3" /></c:DependentObjects></o:DependencyLink>
                    </c:DependencyLinks>
                  </o:Project>
                </c:Children>
              </o:RootObject>
            </Model>
            """;
    }

    /// <summary>
    /// 获取包含悬空引用、未知扩展、未知数据类型与外部快捷方式的诊断验收样例（验证阶段 3 兼容性诊断定位）。
    /// </summary>
    /// <returns>含诊断触发点的 PDM XML 文本。</returns>
    public static string GetDiagnosticStressPdmXml()
    {
        return """
            <?xml version="1.0" encoding="UTF-8"?>
            <Model xmlns:attr="attribute" xmlns:col="collection" xmlns:obj="object">
              <obj:RootObject Id="o1">
                <col:Children>
                  <obj:Model Id="o2">
                    <attr:ObjectID>PDM-DIAG-STRESS-001</attr:ObjectID>
                    <attr:Name>PDM 诊断压力验证样例</attr:Name>
                    <col:CustomVendorExtension>
                      <obj:VendorNode Id="v1" />
                    </col:CustomVendorExtension>
                    <col:GenerationOrigins>
                      <obj:Shortcut Id="sc1">
                        <attr:Name>外部客户模型快捷方式</attr:Name>
                        <attr:TargetID>EXT-MODEL-999</attr:TargetID>
                      </obj:Shortcut>
                    </col:GenerationOrigins>
                    <col:Tables>
                      <obj:Table Id="t1">
                        <attr:ObjectID>TBL-AUDIT-001</attr:ObjectID>
                        <attr:Name>审计日志表</attr:Name>
                        <attr:Code>AUDIT_LOG</attr:Code>
                        <col:Columns>
                          <obj:Column Id="c1">
                            <attr:Name>日志标识</attr:Name>
                            <attr:Code>LOG_ID</attr:Code>
                            <attr:DataType>bigint</attr:DataType>
                            <attr:Column.Mandatory>1</attr:Column.Mandatory>
                          </obj:Column>
                          <obj:Column Id="c2">
                            <attr:Name>空间坐标</attr:Name>
                            <attr:Code>GEO_SHAPE</attr:Code>
                            <attr:DataType>ST_GEOMETRY_CUSTOM</attr:DataType>
                          </obj:Column>
                        </col:Columns>
                        <col:PrimaryKey>
                          <obj:Key Ref="k_missing_999" />
                        </col:PrimaryKey>
                      </obj:Table>
                    </col:Tables>
                    <col:References>
                      <obj:Reference Id="r_bad">
                        <attr:Name>坏引用外键</attr:Name>
                        <attr:Code>FK_BROKEN_REF</attr:Code>
                        <col:ParentTable>
                          <obj:Table Ref="t_nonexistent" />
                        </col:ParentTable>
                        <col:ChildTable>
                          <obj:Table Ref="t1" />
                        </col:ChildTable>
                      </obj:Reference>
                    </col:References>
                  </obj:Model>
                </col:Children>
              </obj:RootObject>
            </Model>
            """;
    }
}
