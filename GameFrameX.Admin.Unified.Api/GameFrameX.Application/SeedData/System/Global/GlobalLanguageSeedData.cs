using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Global;

namespace GameFrameX.Application.SeedData.System.Global;

/// <summary>
/// 全局语言配置表 表种子数据
/// </summary>
public class GlobalLanguageSeedData : ISqlSugarEntitySeedData<GlobalLanguageEntity>
{
    /// <summary>
    /// 种子数据
    /// </summary>
    /// <returns></returns>
    public IEnumerable<GlobalLanguageEntity> HasData()
    {
        var records = new List<GlobalLanguageEntity>
        {
            new()
            {
                Name = "default",
                Description = "默认缺省语言",
                Code = "default",
                CreatedTime = 1704074433,
                UpdateTime = 1704106841,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                IsDefault = true,
                Id = 31699178000000
            },
            new()
            {
                Name = "ChineseSimplified",
                Description = "简体中文",
                Code = "zh_CN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000000
            },
            new()
            {
                Name = "ChineseTraditional",
                Description = "繁体中文",
                Code = "zh_TW",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000001
            },
            new()
            {
                Name = "English",
                Description = "英语",
                Code = "en_US",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000002
            },
            new()
            {
                Name = "Afrikaans",
                Description = "南非荷兰语",
                Code = "af_ZA",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000003
            },
            new()
            {
                Name = "Albanian",
                Description = "阿尔巴尼亚语",
                Code = "sq_AL",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000004
            },
            new()
            {
                Name = "Arabic",
                Description = "阿拉伯语",
                Code = "ar_SA",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000005
            },
            new()
            {
                Name = "Basque",
                Description = "巴斯克语",
                Code = "eu_ES",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000006
            },
            new()
            {
                Name = "Belarusian",
                Description = "白俄罗斯语",
                Code = "be_BY",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000007
            },
            new()
            {
                Name = "Bulgarian",
                Description = "保加利亚语",
                Code = "bg_BG",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000008
            },
            new()
            {
                Name = "Catalan",
                Description = "加泰罗尼亚语",
                Code = "ca_ES",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000009
            },
            new()
            {
                Name = "German",
                Description = "德语",
                Code = "de_DE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000010
            },
            new()
            {
                Name = "Croatian",
                Description = "克罗地亚语",
                Code = "hr_HR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000011
            },
            new()
            {
                Name = "Czech",
                Description = "捷克语",
                Code = "cs_CZ",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000012
            },
            new()
            {
                Name = "Danish",
                Description = "丹麦语",
                Code = "da_DK",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000013
            },
            new()
            {
                Name = "Dutch",
                Description = "荷兰语",
                Code = "nl_NL",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000014
            },
            new()
            {
                Name = "Estonian",
                Description = "爱沙尼亚语",
                Code = "et_EE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000015
            },
            new()
            {
                Name = "Faroese",
                Description = "法罗语",
                Code = "fo_FO",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000016
            },
            new()
            {
                Name = "Finnish",
                Description = "芬兰语",
                Code = "fi_FI",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000017
            },
            new()
            {
                Name = "French",
                Description = "法语",
                Code = "fr_FR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000018
            },
            new()
            {
                Name = "Georgian",
                Description = "格鲁吉亚语",
                Code = "ka_GE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000019
            },
            new()
            {
                Name = "Greek",
                Description = "希腊语",
                Code = "el_GR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000020
            },
            new()
            {
                Name = "Hebrew",
                Description = "希伯来语",
                Code = "he_IL",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000021
            },
            new()
            {
                Name = "Hungarian",
                Description = "匈牙利语",
                Code = "hu_HU",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000022
            },
            new()
            {
                Name = "Icelandic",
                Description = "冰岛语",
                Code = "is_IS",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000023
            },
            new()
            {
                Name = "Indonesian",
                Description = "印尼语",
                Code = "id_ID",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000024
            },
            new()
            {
                Name = "Italian",
                Description = "意大利语",
                Code = "it_IT",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000025
            },
            new()
            {
                Name = "Japanese",
                Description = "日语",
                Code = "ja_JP",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000026
            },
            new()
            {
                Name = "Korean",
                Description = "韩语",
                Code = "ko_KR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000027
            },
            new()
            {
                Name = "Latvian",
                Description = "拉脱维亚语",
                Code = "lv_LV",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000028
            },
            new()
            {
                Name = "Lithuanian",
                Description = "立陶宛语",
                Code = "lt_LT",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000029
            },
            new()
            {
                Name = "Macedonian",
                Description = "马其顿语",
                Code = "mk_MK",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000030
            },
            new()
            {
                Name = "Malayalam",
                Description = "马拉雅拉姆语",
                Code = "ml_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000031
            },
            new()
            {
                Name = "Norwegian",
                Description = "挪威语",
                Code = "no_NO",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000032
            },
            new()
            {
                Name = "Persian",
                Description = "波斯语",
                Code = "fa_IR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000033
            },
            new()
            {
                Name = "Polish",
                Description = "波兰语",
                Code = "pl_PL",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000034
            },
            new()
            {
                Name = "PortugueseBrazil",
                Description = "巴西葡萄牙语",
                Code = "pt_BR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000035
            },
            new()
            {
                Name = "PortuguesePortugal",
                Description = "葡萄牙语",
                Code = "pt_PT",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000036
            },
            new()
            {
                Name = "Romanian",
                Description = "罗马尼亚语",
                Code = "ro_RO",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000037
            },
            new()
            {
                Name = "Russian",
                Description = "俄语",
                Code = "ru_RU",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000038
            },
            new()
            {
                Name = "SerboCroatian",
                Description = "塞尔维亚克罗地亚语",
                Code = "sh_RS",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000039
            },
            new()
            {
                Name = "SerbianCyrillic",
                Description = "塞尔维亚西里尔语",
                Code = "sr_RS",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000040
            },
            new()
            {
                Name = "SerbianLatin",
                Description = "塞尔维亚拉丁语",
                Code = "sr_ME",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000041
            },
            new()
            {
                Name = "Slovak",
                Description = "斯洛伐克语",
                Code = "sk_SK",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000042
            },
            new()
            {
                Name = "Slovenian",
                Description = "斯洛文尼亚语",
                Code = "sl_SI",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000043
            },
            new()
            {
                Name = "Spanish",
                Description = "西班牙语",
                Code = "es_ES",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000044
            },
            new()
            {
                Name = "Swedish",
                Description = "瑞典语",
                Code = "sv_SE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000045
            },
            new()
            {
                Name = "Thai",
                Description = "泰语",
                Code = "th_TH",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000046
            },
            new()
            {
                Name = "Turkish",
                Description = "土耳其语",
                Code = "tr_TR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000047
            },
            new()
            {
                Name = "Ukrainian",
                Description = "乌克兰语",
                Code = "uk_UA",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000048
            },
            new()
            {
                Name = "Vietnamese",
                Description = "越南语",
                Code = "vi_VN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000049
            },
            new()
            {
                Name = "EnglishUnitedKingdom",
                Description = "英语（英国）",
                Code = "en_GB",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000050
            },
            new()
            {
                Name = "EnglishCanada",
                Description = "英语（加拿大）",
                Code = "en_CA",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000051
            },
            new()
            {
                Name = "EnglishAustralia",
                Description = "英语（澳大利亚）",
                Code = "en_AU",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000052
            },
            new()
            {
                Name = "EnglishIndia",
                Description = "英语（印度）",
                Code = "en_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000053
            },
            new()
            {
                Name = "ChineseHongKong",
                Description = "繁体中文（香港）",
                Code = "zh_HK",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000054
            },
            new()
            {
                Name = "ChineseSingapore",
                Description = "简体中文（新加坡）",
                Code = "zh_SG",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000055
            },
            new()
            {
                Name = "SpanishMexico",
                Description = "西班牙语（墨西哥）",
                Code = "es_MX",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000056
            },
            new()
            {
                Name = "SpanishArgentina",
                Description = "西班牙语（阿根廷）",
                Code = "es_AR",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000057
            },
            new()
            {
                Name = "SpanishColombia",
                Description = "西班牙语（哥伦比亚）",
                Code = "es_CO",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000058
            },
            new()
            {
                Name = "SpanishChile",
                Description = "西班牙语（智利）",
                Code = "es_CL",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000059
            },
            new()
            {
                Name = "FrenchCanada",
                Description = "法语（加拿大）",
                Code = "fr_CA",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000060
            },
            new()
            {
                Name = "FrenchBelgium",
                Description = "法语（比利时）",
                Code = "fr_BE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000061
            },
            new()
            {
                Name = "FrenchSwitzerland",
                Description = "法语（瑞士）",
                Code = "fr_CH",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000062
            },
            new()
            {
                Name = "GermanAustria",
                Description = "德语（奥地利）",
                Code = "de_AT",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000063
            },
            new()
            {
                Name = "GermanSwitzerland",
                Description = "德语（瑞士）",
                Code = "de_CH",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000064
            },
            new()
            {
                Name = "ItalianSwitzerland",
                Description = "意大利语（瑞士）",
                Code = "it_CH",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000065
            },
            new()
            {
                Name = "DutchBelgium",
                Description = "荷兰语（比利时）",
                Code = "nl_BE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000066
            },
            new()
            {
                Name = "ArabicEgypt",
                Description = "阿拉伯语（埃及）",
                Code = "ar_EG",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000067
            },
            new()
            {
                Name = "ArabicUnitedArabEmirates",
                Description = "阿拉伯语（阿联酋）",
                Code = "ar_AE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000068
            },
            new()
            {
                Name = "HindiIndia",
                Description = "印地语（印度）",
                Code = "hi_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000069
            },
            new()
            {
                Name = "BengaliBangladesh",
                Description = "孟加拉语（孟加拉国）",
                Code = "bn_BD",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000070
            },
            new()
            {
                Name = "BengaliIndia",
                Description = "孟加拉语（印度）",
                Code = "bn_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000071
            },
            new()
            {
                Name = "UrduPakistan",
                Description = "乌尔都语（巴基斯坦）",
                Code = "ur_PK",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000072
            },
            new()
            {
                Name = "MalayMalaysia",
                Description = "马来语（马来西亚）",
                Code = "ms_MY",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000073
            },
            new()
            {
                Name = "MalaySingapore",
                Description = "马来语（新加坡）",
                Code = "ms_SG",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000074
            },
            new()
            {
                Name = "FilipinoPhilippines",
                Description = "菲律宾语（菲律宾）",
                Code = "fil_PH",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000075
            },
            new()
            {
                Name = "TamilIndia",
                Description = "泰米尔语（印度）",
                Code = "ta_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000076
            },
            new()
            {
                Name = "TeluguIndia",
                Description = "泰卢固语（印度）",
                Code = "te_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000077
            },
            new()
            {
                Name = "MarathiIndia",
                Description = "马拉地语（印度）",
                Code = "mr_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000078
            },
            new()
            {
                Name = "GujaratiIndia",
                Description = "古吉拉特语（印度）",
                Code = "gu_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000079
            },
            new()
            {
                Name = "PunjabiIndia",
                Description = "旁遮普语（印度）",
                Code = "pa_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000080
            },
            new()
            {
                Name = "KannadaIndia",
                Description = "卡纳达语（印度）",
                Code = "kn_IN",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000081
            },
            new()
            {
                Name = "SwahiliKenya",
                Description = "斯瓦希里语（肯尼亚）",
                Code = "sw_KE",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000082
            },
            new()
            {
                Name = "AmharicEthiopia",
                Description = "阿姆哈拉语（埃塞俄比亚）",
                Code = "am_ET",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000083
            },
            new()
            {
                Name = "HausaNigeria",
                Description = "豪萨语（尼日利亚）",
                Code = "ha_NG",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000084
            },
            new()
            {
                Name = "YorubaNigeria",
                Description = "约鲁巴语（尼日利亚）",
                Code = "yo_NG",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000085
            },
            new()
            {
                Name = "IgboNigeria",
                Description = "伊博语（尼日利亚）",
                Code = "ig_NG",
                CreatedTime = 1705990121,
                UpdateTime = 1706612441,
                CreatedId = 1300000000101,
                CreatedName = "超级管理员",
                IsDeleted = false,
                Id = 31699179000086
            }
        };

        #region 处理 JsonIgnore 的Property

        #endregion

        // 后处理数据的特殊字段
        //for (int i = 0; i < records.Count; i++) { }

        return records;
    }
}