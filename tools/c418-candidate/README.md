# C418 独立编译与测试

正式解决方案保留 52311b63 的宿主、JWT、目录写库、应用授权和全部既有检查。未经验证的 C418 实现和相应用例仅由本目录的 Candidate.proj 编译。部署配置和环境中没有切换授权行为的入口。

从仓库根目录运行以下目标。输入为当前已提交的 HEAD；对 git archive 导出，传入同一提交的 tar 文件。每次建立独立目录，完整运行候选的解决方案或测试。需要保留构建目录和 TRX 时，传入一个尚不存在的 OutputDirectory。测试数据库使用与现有测试套件相同的独立实例。

```sh
dotnet msbuild tools/c418-candidate/Candidate.proj -t:Build
dotnet msbuild tools/c418-candidate/Candidate.proj -t:Test -p:SourceArchive=/path/to/commit.tar -p:OutputDirectory=/path/to/new-directory
```

source/ 下的相对路径就是候选编译时的源码路径。以 6019cdb3 的原路径可以逐文件比对。独立目标共用未变化的正式源码与生成器。反射签名方法只参与独立候选和离线基线工具的编译。独立目标另恢复基线工具在 6019cdb3 的原始路径引用。候选预检继续在首次写入之前拒绝缺分类来源的动作。
