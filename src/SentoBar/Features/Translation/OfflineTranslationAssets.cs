using System.Collections.Generic;

namespace SentoBar;

internal sealed record OfflineTranslationAsset(string Title, string Url, long Bytes, string Sha256);

internal sealed record OfflineTranslationPackage(
    string SourceLanguage, string TargetLanguage, string Folder, OfflineTranslationAsset Model)
{
    internal long DownloadBytes => Model.Bytes;
}

internal static class OfflineTranslationAssets
{
    internal const string RuntimeFolder = "python-3.13.12-ct2-4.7.2";
    internal static readonly IReadOnlyList<OfflineTranslationAsset> Runtime = new OfflineTranslationAsset[]
    {
        new("Python 3.13.12", "https://www.python.org/ftp/python/3.13.12/python-3.13.12-embed-amd64.zip",
            10941233, "76F238F606250C87C6BEAC75DCCD35EE99070A13490555936ABB6CB64ECCE3D0"),
        new("CTranslate2 4.7.2", "https://files.pythonhosted.org/packages/b4/a2/909ce8b121c0148762e49dfda71bcec9b57c502dcb68e879ba5d84370d75/ctranslate2-4.7.2-cp313-cp313-win_amd64.whl",
            18845965, "E329AF76BBCD0C488F8A191FE6C988C3CA9FE09D3086F8469702DC906A8B4066"),
        new("SentencePiece 0.2.1", "https://files.pythonhosted.org/packages/dd/e9/932b9eae6fd7019548321eee1ab8d5e3b3d1294df9d9a0c9ac517c7b636d/sentencepiece-0.2.1-cp313-cp313-win_amd64.whl",
            1054669, "10ED3DAB2044C47F7A2E7B4969B0C430420CDD45735D78C8F853191FA0E3148B"),
        new("NumPy 2.2.6", "https://files.pythonhosted.org/packages/cb/3b/d58c12eafcb298d4e6d0d40216866ab15f59e55d148a5658bb3132311fcf/numpy-2.2.6-cp313-cp313-win_amd64.whl",
            12610885, "B0544343A702FA80C95AD5D3D608EA3599DD54D4632DF855E4C8D24EB6ECFA1C"),
        new("PyYAML 6.0.2", "https://files.pythonhosted.org/packages/fa/de/02b54f42487e3d3c6efb3f89428677074ca7bf43aae402517bc7cca949f3/PyYAML-6.0.2-cp313-cp313-win_amd64.whl",
            156446, "8388EE1976C416731879AC16DA0AFF3F63B286FFDD57CDEB95F3F2E085687563"),
        new("setuptools 80.9.0", "https://files.pythonhosted.org/packages/a3/dc/17031897dae0efacfea57dfd3a82fdd2a2aeb58e0ff71b77b87e44edc772/setuptools-80.9.0-py3-none-any.whl",
            1201486, "062D34222AD13E0CC312A4C02D73F059E86A4ACBFBDEA8F8F76B28C99F306922")
    };

    internal static readonly IReadOnlyList<OfflineTranslationPackage> Packages = new OfflineTranslationPackage[]
    {
        new("en", "ru", "translate-en_ru-1_9",
            new("Argos EN → RU", "https://argos-net.com/v1/translate-en_ru-1_9.argosmodel",
                195746693, "591D743AE103752B88FFC38785C50421320F4EFF93C8967E0D3D2E14D4E27811")),
        new("ru", "en", "translate-ru_en-1_9",
            new("Argos RU → EN", "https://argos-net.com/v1/translate-ru_en-1_9.argosmodel",
                156239112, "E9BA8BF722D10A4A4C39F74289D5938FD47EAC08DBE4ED0AFD22D89445A5C3AC"))
    };
}
