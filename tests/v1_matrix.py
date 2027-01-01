"""Check V1 acceptance evidence. No gate is inferred from a reference fixture."""
from collections import Counter
import csv
from hashlib import sha256
import json
from pathlib import Path
import re
import sys

ROOT=Path(__file__).resolve().parents[1]
DOC=ROOT/'docs'
SOURCES={'E':ROOT/'examples/README.md','S':DOC/'StructureTests.md','F':DOC/'Features.md'}
SPEC='ID 里程碑 来源 类型 预期 视图要求 设计依据 样件编号'.split()
NATIVE=('几何 尺寸 加工面 贯穿 深度 余厚 数量 语义 原生关联 SLDDRW SLDDRW关联 SLDPRT SLDPRT关联 '
        '主视 俯视 侧视 轴测 背视 剖面 局部视图 改模重开 重复执行 拦截 PDF').split()
HUMAN=['视觉','实印','工程师实操']
CLOUD=['研发云']
GATES=NATIVE+HUMAN+CLOUD
PROVENANCE='证据版本 基线commit 构建commit 安装包SHA256 DLL_SHA256 探针SHA256 测试证据 验收记录SHA256'.split()
FIELDS=SPEC+GATES+PROVENANCE+['状态']
STATES='已通过 部分通过 未开发 失败 原生通过 待人工验收 待研发云验收'.split()
BASE_SCOPE='28cbe85da1a203cc55bcc9d557f749364d4dc70d5df730ef625be43d76567e56'
SCOPE='8f3cdb86c07c4a73883d504b0572e3153a8022d81cb03f06a0ca3f91c291b5b5'
SLOT_CASES={'N20':'arcslot','N21':'notch','N22':'r3front','N23':'r3rear'}
SLOT_MODES={'eng'+site+suffix:code for code,site in SLOT_CASES.items() for suffix in ('part','drawing')}
UNKNOWN='待核'
# Inner installer archives, not the outer engineering handoff ZIP.
PACKAGES={
    'C':('2407040893d0848927f1dd143379f49ad3e4e6764727e580b415b7ce133f3856',
         '342a97b1ef593ec29954529c05c31a01df5d55ca316a2fd8893b709a96d72237'),
    'D':('12fc2d5b48a49a586c205123b8d07d621d7f439070b3f084b10e223df66a67a4',
         'cfd12a3eb06037afd40586a774d8092edb16319e7d405dc12b710c5bfabdda47')
}

# The "passed" result of h13part means preview/discard completed. These
# immutable IDs and output hashes also catch bare IDs and renamed artifacts
# on a clean checkout without access to the local reports directory.
NON_RELEASE_RUNS={
    '3d0649a609f340dfb86239ac4d6a954a',  # R208 P06
    '4cbf4889505c4a7a822a49f87ddc05bc',  # R209 P06
    'ad659ab05a9949409bcee29df2854e6b',  # R206 P06
    '1a79c41dd1c747d79411e5af53c3a239',  # R207 P05
    '7a1888e3624544b1a3cc72e4b42d64ca',  # R204 P05
    'dc36966b464445d5a05fbe6410e903e2',  # R205 P06
    'a17d4eb4c2d84c5c8e41404828a867c8',  # R200 P08
    '9e6aed2ef5ea41f48d7871f3f2ef8508',  # R201 P08
    'e528a4bb49964ec492d069fc2c9e1cf4',  # R203 P08
    'ee04e67b278044199fdd23634d8350c2',  # R197 P02
    'dc4fa209f04f42f4b3864dbbbf8a9ad2',  # R191 P01
    '3304e66d611b42ec844a69dfe320a6aa',  # R192 P01
    '44202b7568664f698804f2e80649f95a',  # R193 P01
    'c9620243ff774ce1bbfdbbe050072fc8',  # R188 settings only
    'ff9de8f6fd4c4a829605923d29159fc9',  # R187 application event after export
    'e91c00e117504266bd32a128c4084238',
    '7e01c00e44614e19aca2ca937155072e',
    'c247640781ae419e80ea997373b3bd23',
    'ba595dff009d4ee1bc9ed409f5677863',
    # Failed deliveries and PDF negative controls. Clean shutdown alone
    # cannot establish a successful drawing, even if trial.stage passed.
    '19cbde0f8e8244e59f710abe3d1c9c3e',
    'a0fc0c0b3f9c43bd9b2249f5cb194a61',
    '1186aae2e5854dc49dfa62fcf220a37f',
    'abd9ad9e810f43c4abfabbe96bc4b977',
    'a65639741e6642a18722b79faf77e8bf',
    '676f54c088774aa89860eb8ff2b4a636',
    'dcd4c764088a4f6da3464cf0e7e24527',
    '640349ca1fcd45d4bc7364f40e1dddd0',
    'c5d60fab976c4dca8c81db927605faa3',
    '81e7b786e3d44d82b31810aee6e65113',
    '6e1f01f4e48d4f1995d297a7f69620f1',
    '4d671d95db724343a145f3657c2e78fb',
    'ab9ed5c276454b549196fa1a427c3571',
    'f3db0f128e49410a99365e1321a81fe9',
    '047ac9f3480d4c3a8c5ef1f2484e2856',
    'edd34d5b600c47f588c2c1344235061d',
    'cb2d6d268df04fe8bcca6c1e8213ee60',
    'ea4c44ff4ada400c88389a6074dfbc98',
    '9088c8a106074c62b48b0c4eae3fe9ee',
    '5f44744c38af46a793168e6ed4e5f39d', 'dc08e8a1c13f4655936bf26c426079a7',
    '702ef858178d4f32804fe6920f0b33e8', '97a1cc9fd23f40548b4e1adfca2daf88',
    '3fa1430ba71b40b3ae6e6497c4b03fc4', '2c35713404a146a9b216cc832a377f0e',
    'e658167aaa2b4fcc82016d2511810c18',
    # Installed drawing round 51 stopped before the repeat command.
    'a303ad8de7634dbc8ae8072a7a2665d5',
    # H13 model change: shutdown crash (53), interrupted controller (54).
    '54451effd1704615bd5920298e0748b9','e12ea0a377b94d24aa842cdbd5d52736',
}
NON_RELEASE_HASHES={
    'ebf96f28b280ea0c057c3319c4c446f3e75b2b11e9e25cec6ba5c583b74b9672',  # R208 P06
    'eb218579981bec3df4ae9a3629c69c3641e5609788f708ccb216cd0a20c9ea89',  # R208 P06
    'af9251bbf48b43b9dfb57844722cb2f40a29a5ebb6e52bba58dc56d2a5bc4f7f',  # R208 P06
    '5c451c9cca209182d9153948fa23ea33d94e43e5d056a315906c1b10fb725b39',  # R208 P06
    '6a41141c32d89a7dad5bd7609acc9ff8537bc9d0d41c33fae5284d4401583267',  # R208 P06
    'b61718486860a7d21839b4d882cc1c0fa53165e65fa828236e9a6423b3f32ca7',  # R208 P06
    'a188d9b08474ac4393e7963d9de3ebd77b2e4cdd3d4767af123c8dcf4e3b91a7',  # R208 P06
    'f79c292b52098a91288a0830fadbe4a85a0cf743d29dded9b376bd3a71f8ea9d',  # R209 P06
    'b0e5400c28aea8b5353eebae82dbc8cb66fb5d9aef42072fb5a0883998d3cfbf',  # R209 P06
    '634258d9c1bb2498eb8d60b4dc7df43c00707d34cddd21e7622ca6b829222b84',  # R209 P06
    '4cbe5870c1a3aef10f5462abd6ec80ab12e0d0056837e0c897c8af610f06afbf',  # R209 P06
    '5717b3ef42a4f9e9cdbc28a99453d4caaff28ed91fc3f89c639fbaae547fbabc',  # R209 P06
    '5e18ba5cb4d5f5a9751c8518fb187169ce191d8688d8d11cd90e9a9b7e88da48',  # R209 P06
    '50b3dba7a73873b2c07a58c74558abafc8ca75282a3c91bed693d906b330eb39',  # R209 P06
    '2b615351cd90c07247ccb72256c6258c3d1e0f3141aa9858cbd8c7d4f942b7d9',  # R206 P06
    'defad8c2b0b40fe0d03e2fc3d9554cb4f672586d0f3d6f8c2d511164d26bc515',  # R206 P06
    '5ba33e74feac14fe3811c16c3cfe9980efabbf6c8171adfab0b8b2e34e08124a',  # R206 P06
    '4ce05bb1e1b247b322a6a182d7c0522ee9b22b9860d3dd7abff613943c52f62e',  # R206 P06
    'ac0e531e8310546edfa99a4e3bf2a2baebe2f3b5478db8a79f911f23e548c1a5',  # R206 P06
    'adb18470c64141baa25257510afda857770c530e390395d5b1498d207df93806',  # R206 P06
    'acefb535536f8f2c6cba564e4cbfe513d4acfab1e3c89d531dc48395e2ffc74d',  # R207 P05
    'a2ea52138d458ba7f08781a0ac2f6104416b860feec006fe0ff6d18da4d4fddf',  # R207 P05
    '23e18207d5d6f21cd0785beaf7148ab3c8f73edbf6a1e572d25bba619e12a760',  # R207 P05
    'c716405dd4918f358ccdc1a3db470e521e9115402e199f7c0605d1c727f98b67',  # R207 P05
    'c5ae9a4be2728d4ba7d7575d1f1b766d77d616a25197bbbf43996fc02e9c4b44',  # R207 P05
    '85230210b09a835d7ce006b48a8455d543b5eacd6cd13a51a630a7ff0113955d',  # R207 P05
    '9ba65436ad408f582501dcaffc5782711993550c499e680d0cf6115742a3d8dc',  # R205 measure
    '7d70f2e8d4023f31a4733f2bb041b5b3490eeeb31c5dadd451f9b5d0e078157d',  # R205 volume
    '207fbf99514b75f650b4ba5aeb286585fc22239ae9b562206ea092b9061a1dfb',  # R205 second
    'b7804fa806040aadeb2f9cbcf36888199ba2efad0d725b19f0657adfb8d666b7',  # R205 save
    'bfb5a978c21379cea92e868c4a77691f1b1e7df356b8af08475ac7a9891050a5',  # R205 archive
    '966da6a7cfb9c75bfb90c8c3a2372c1f5b64a55e6b3575cd4f3ea025a904a721',  # R205 close
    'd280496e9bb37f21cd72a4e3d87fa609487d7daff8c43ac2f3036d1f04453338',  # R205 post
    '68ab65b4ac8d2980adacd0c262c170116ae2a1a593b1041560a10085c20f60cc',  # R205 辅助留档零件
    '356afd073b686e2d53fa5a6c32fe67b5e386ae5ab5b391c4f361ed2fcee48ea2',  # R204 P05
    '23ff4c4aae621dffdb410a146bbde7d841bfba9a99e0131d1cccd0c48dd2e877',  # R204 P05
    'bd7c51a0ad1baec5c20f92c33fca75d0347ae407fd1149a67fbf3783dfde61dd',  # R205 P06
    'fbb3e19abe1d03f6f330081b0850a5166c2fe010786ba1bd665997f630ba716c',  # R205 P06
    'c6f45e13ff4a1ff955c7c93f2d334ec393d62df9c7686fe00f1b45fbd61cd3f7',  # R200 P08
    'd992b7e5b0d4d7fc36f8acb633525b5165d2455bafa26d66acc6786bd40b4db4',  # R200 P08
    'a120cfd7df3b30eab34360cdd9b8c0d02a75e884d1004bf86cc7137ba90b96a5',  # R201 P08
    '81cfc9846a0d5f7bc1e47348b7ef684e42d0d3d1f70949c413cd70dd87e3b21f',  # R201 P08
    '1900de24aa774b509c470e1c62c4257b58f1913a174b0d8a8c8df5ad73492074',  # R203 P08
    '10f494bd721be1aeb1ecf85a49275087f9ab9545e775934b63c9eeb7d17b8278',  # R203 P08
    '3e5f37bca52f6805520db4d65881a9282c20367aa8a5d2e35bb719902e963eda',  # R197 P02
    'af7b2bde5e334c8710a1f31078413901cb6025a98524fd14cc6a833bce12d103',  # R197 P02
    '5026fdc3537b4cefc63c6865c16dd585bf5d9b6167127b5be6e5ec881f318a84',  # R191
    '88628f34421cdfd6f8eadf98151cfda3d156130876a536cd01ba54e85ce5bdf7',  # R191
    '19d139c447842bcc5540506f1be911dc632203f6c529b456c4a4498f56d37255',  # R192
    'afaaeb3f39f5c60ca5e83d588fb182f676a71ad416785147f2b9581b31421bb8',  # R192
    '66ef8d267ceee8f062b40b4a1aa12495fc9d55e4ccd918d2e7668c879d632d14',  # R193
    '545a57ab7bd46e9ade8250a5dea3128118c932d0749c2e239e9f5c2b9d73faa6',  # R193
    '7a6857c819ce45de0520ee6907ca742a0925fcd2335dabc14af7a83f4c8c23d3',  # R194
    '70f8834520fba703705d8504974a2329cbb41be8173525ea4907c7da8879254c',  # R194
    '99dcf32268555e793f569b8c11f6335998a1033401f1081d655933f2fb5f01d5',  # R194
    # R188 settings only
    '5041ec53167ae4c87361b965ccf903f53798666ebf96b7f2f10e37e0250a3f6c',
    '7dfb32e2bed5dd6a333217a27742f512b8b27c1ab476334325da81dd983d1b27',
    # R187 application event after export
    'a428dd8b599f981d173de72def8bd162381080e62f093cc47464c0205b997a41',
    '5a63d84055bd06453a1fac8014220e315b7615b6ed9bc4968e67a6e8208fbb95',
    'f8431455d1a81ef01a3f125d896bbfe8454d9bdb9c85ebce955f213a3b9ef691',
    'f8ca0610eeb0864379df075b4c4d663afa1c97de4bd74d9acf49e469d6402c46',
    # R184: native R3 front review rejected.
    '032daa63fcb98b781b3cf8abe83bf418b510d0b23107fe0aee80137b07cabddf',
    'c32c40fa8b6e4ef977515282f28a2580e99f23965f8d99427d5202bd1d2f9ace',
    # R183: native R3 front review rejected.
    'e5c4fee63c3242c25543187fe74b76f3354f59c9d0cb5599b74ef0d545118d82',
    '41182249dc4e5ae5934ad4087a7c30c258455c8721bc9847ec76b7258b77f1cb',
    # R182: P03 blocked before delivery. Clean exit is not acceptance.
    '3fede8dea32a894a1b12230851d313f51869ab037a721657aa8b9e056b4738b8',
    '28976aed09abb004ed16c9380c8f5e36911b0ca704df6ecffaf549c1fd7c9634',
    # Failed deliveries and PDF negative controls. Clean shutdown alone
    # cannot establish a successful drawing, even if trial.stage passed.
    '8c8ebf2022ccad71f8914bbe21cd75639f090e0f47a829e2deaeea14ee61f18d',
    '9506f2ed6dbfd544a38cf29ee92d00f2f58b63952d15c20418e4408e88244d61',
    'ffc325f713eb3c6e172e44a02c59c2b90a8242f3e226d060cdd6c6ea5600b0a1',
    '34d18b62230dca6869272e8cd9098bc97008072b3faf82e40fe1421dd1a4fe1e',
    '391d0b0756c76366b3aa83f98fcd4c06cb27dc77359bb5695542cc725deec777',
    '33d4602249894e2147f075d802e99bf70538177e2ae97d93c15c0fc47b898328',
    '56704038c444aa6ec32c37371c2633e7da3083adeaf212e3b65329b277de8dbc',
    '38c62a43de8ffb4fe897f340a3fa01cfb36b12c8849d715827e2cc31bf25f78b',
    '0bb18926021960ae349811b27fc4e44290c1283fee47a4e7caa74d9caf500733',
    '73660e44fbdca6e575a5ddb6dacc8f512b5fcf591e0c173bc2e4417a141f78b3',
    'df0e0e2e42186dad1732b25e48d50a46eb15caf7957f51d032affc88f696e73c',
    'a4ad87d4d03651b6319b95eae2911dd6f75e513476125a76d11a701694ad2db5',
    # R170: blocked G56, separate interactive recovery.
    '8e0bf0ac70c821c11a72932965df85797f8b98943ee33370ddd18a63cd45999e',
    '829f7ffd54e39053c13d80c9f0661b22d12467b7c9b15cbaa2b997aa7996b973',
    '2a28f0bb98001a5be08d22fd97a31198387112c1d086de2a90d8e1d06872be79',
    # R181: G67 front pocket edge selection, separate recovery.
    'c7fbfcd6d0ed9e31854791297844c9949daa178faa61081cb87ccc056dd6948a',
    '97b87e89b638d4b306149f5a345990a6cf1a64b9621cb993d15e31a06e0bd82d',
    '1d4358e221a1c69f9a1c908ac1e3ddb9fdb2a6a8cc106760bea559335bdd28ba',
    '1fb631aef514c9c841471caf1444f68b508a892733c19605edcf5d1be6729ae5',
    # R180: G64 on the front pocket, separate recovery.
    '681dc055eadbccd839567d050e1369d1966d3bc8d7abc150d6af2602c4469e5a',
    '0cdff9f425a7acf4634456f686e56d80aa15e143c60fadfd4a1edf300ece6f42',
    '79a66c8c96aee909e0e34aefe4d40647eaf9323f5ef3e67b26166933f69a9a73',
    '367c5c4ec5945782b6f96a33ab6ad4b1ba392b8c3600ef091e152107df4b29d2',
    # R178: files survived, but the controller stopped before exit evidence.
    'eeb8bfb9a9c1d794ae6a3bb18bfae2a7da60515765d7f19ec74c773b60c8637c',
    'b0845bb0b59a4451682df1e12561ac6bef21467dd0edc933f0bde923fc4636ee',
    'c1669ac17aaa3cc26c50157eae5b8087df7ec7e78159cf403670430dfedd0afa',
    # R176: rejected by host PDF inspection. Guest receipt, controller
    # receipt with probeCleanup, linked drawing and PDF are all non-release.
    '46d4078efbff64a570c7dfb7d55dbfad722359a4bb82f223f0d8b06b83f883a2',
    '318ee21814dcdc196b752ba5f21a20013495a919cd3d9e4f0c21e345d9052a47',
    'ad4c9cca2a335e2d525f5ef3f34cca6d505e9e8f351f86f74883e0b89e6fc825',
    '512a18bdfd2af27cdf4338cdee832116600268d18f85ef980ae135b375659fc6',
    # R169: native session clean, original notch PDF rejected.
    '8f0072c3e19905b8233ddc72f3652bfe792732ea865c8d671e28dd16272cc034',
    '233b9a4475ab468b196efc493c4accd61c5e8d5c5a195cc2560773e21354d1c7',
    '6da843b7fabb5145ca62968586712a91181d851ad49dc1166cdeb313c7238026',
    '49c005d3cb9b52b5777665d74f80621e9da88dbb0295f89d800b6f36fccf33bc',
    '11a4b04d1e8641f5f6bb5c816a86cf6b294fe28908daaf8b1473b70117654fdc',
    '44c0e445444dbda77a17baffde38ee9f3af2008d294fb26b0eb40e48e3c4d841',
    '530250304d324ad2903535a04ce981f6e008171aa60f380a3b5802c5946d1c7d',
    # Failed round 51 log and both original outputs. The shared input
    # model and product build are valid inputs for independent reruns.
    '20b58d53d9fc185d7c35945a55191ca6209a515035540570274c11cc45f950ef',
    '452f0b8e864222c2b67a365b281c0429a4bdb64b056e6537099282835dd4c2b5',
    'cee3022d89fd766a4e3b370bdf07495a70e522d394020057e7ac188be6163abe',
    # PrintReference.pdf including superseded layouts, and CornerProof.pdf
    '7825080aee20d27c5583eb573bd260c5f9f4925e4740081a2c77171d1f7b015d',
    'd0be0e3472a9492e5d8fd93fd104bad3ed6b3a04d8c0586c7de6dfc378bb10d1',
    '58cff143526101e58bd1a23d248bffe6bbf15a1b8894ea661d5c428602860a0a',
    'dc17634da55be6756bac5f064c60f69ce9d81740fb93469abeffd203b389cb3d',
    # H13-preview-only.pdf (36, 37, 39, 40, 42, 45) and H13-pilot-only.pdf
    '6372388a4f72955a03106620b4f3b0aae7623f221420865484998294c4b820f5',
    'f4f46f31e7554af0fa0652e76888fbfed575493279d86a986ca521e01420bf2e',
    '5755527eea8fe629b4f6d148b2fc002a0d06447cfde248ce4abdb64c0c4fdf44',
    'e884bda7d3b0a462ed339f777bee2ce2707966a53ce8352c4d3ad90e94e0c021',
    'a0fbc101b240d0af082dc7487fe60c05e41cb3db87591c7541aa041aa3a22ef1',
    '8b084fd90a9b285641a4b8d8e5a0b69411296972e351fc250a28a4a24757fadb',
    '0b2b65a54388a6110c58b04f8bef1577f97ca4cb3430db1e80a0748ac563e909',
    # Unmodified h13part output.log for each successful probe listed above
    'b2546b4561c97855712a6c2139fc57b4b001b92ca505c254a0d0035317aef8c8',
    'd59101f1467b90744643e50f2e5c554e6c5f182319cf27deffb67d32dbeabb87',
    'ef61575b3c42cb6c06c089e933feb7399589df4d1245eafce8bbfd36c511cb37',
    'd8e8ad0cd4546715b6e84e19d9a4ad34393e0ed7c8749c84a958af2aafe51696',
    '6d5f5af31faf9621d1f47f3472af7d65f4049391ae47430445612ea6c32ba361',
    '05b4725fd6fe529544f85efd9d34db06d17836f3f0724a5f54d36b395cf8d79b',
    'd3de07cf21157c59749efa9ceeb91eeda56c0a2965e26b05000537fccd87a98c',
}
NON_RELEASE_SOURCE=re.compile(
    r'(?<![a-z0-9])(?:h13part|engbm02pdferrordrawing|SLDPRT-preview-discard-only|H05-diagnostic-only|'
    r'H13-(?:preview|pilot)-only\.pdf|H13-(?:axes|reopened|review)-only\.txt|'
    r'(?:PrintReference|CornerProof|V1Atlas|R2-vs-native-preview)\.pdf)(?![a-z0-9])',re.I)

# Historical short runs document partial coverage only. Bind the reported
# gates and build to their exact case. Raw records live outside Git.
FINISH_MODES={'eng'+site+suffix:code
              for site,code in [('eqbevel','P01'),('difbevel','P02'),('outerround','P03'),
                                ('innerround','P04'),('angley','X10'),('anglez','X10'),
                                ('raisedstep','P07'),('raisedboss','P08'),('raisedrib','P11'),
                                ('deepchannel','P05'),('crosschannel','P06')]
              for suffix in ('part','drawing')}
FINISH_MODE=re.compile(r'(?<![a-z0-9])('+'|'.join(FINISH_MODES)+r')(?![a-z0-9])',re.I)
SLOT_HISTORY={
    '安装版/R204+R207+R212+R213':('P05','6356f983ab277fd39e3676866380d03d30381f6caf591bb16cab5048e764aa57'),
    '安装版/R205+R206+R208+R209+R210+R211':('P06','dc00e5009a5c6b9ec88df64b9ba58632e72d8b86d5a488e331b78244c421d4e3'),
    '安装版/R205+R206':('P06','9c21b7645200302739db4eba43a22ea900302c02ec0d8c7a6de8e1ee9f509906'),
    '安装版/R204+R207':('P05','dc8cb8658293062b662e5ba2ebe6ceb6e80855c18d1a6e88d03f67b6a34013d4'),
    '安装版/R204':('P05','6b827f5d742159ac9ff3350f7a0d6fa79f57e259379f5d98a439e427f8efc18b'),
    '安装版/R205':('P06','0932e7034426691540ff48caacb6f82cda0948f2e5e075c657a43cfd2e9b859a'),
    '安装版/R200+R201+R202+R203':('P08','9ac9d7422fc194af1c48a4a7545398810fb35dd3c40531e9a7aee86be6472759'),
    '安装版/R196+R197+R198+R199':('P02','b88d38922e6f7c8ff7150a5c0b09885e00136e107be7fdc5535d65bf5d78b710'),
    '安装版/R191+R192+R193+R194+R195':('P01','19f3d14452312741002a7375c7b8ebba01d5d3c19480edc23ea6b1b5b6bc991f'),
    '安装版/R185+R186':('N22','bb614b9d2a99ae3947bcee85a7237a27b0b2f67dd30d4f4b473d866f3d0c26e3'),
    '安装版/R187+R189+R190':('N23','3c150900610f958e956712af751324180b7d3f78749b20c0fca834bafcc7f075'),
    '安装版/R159+R160':('N20','b8b575a24a00558558cb7b347decfc7393d8c59b2f42bee2f1c7db361623f469'),
    '安装版/R177+R179':('N21','180e61c9b766220a30bc17c51a9d00eb0ba299c3f7d4d50eecc8d56a0db4dae3'),
    '安装版/R182-P03':('N22','a18e420e5c8b78b1028e1bbed7d3662dfb9bea04083536f987aba09a8985de57'),
}
# Run, guest receipt, host log, native drawing and PDF. These originals
# cannot be relabelled as a different sample or a frozen release run.
SLOT_SHORT_IDS={
    '3d0649a609f340dfb86239ac4d6a954a',  # R208 P06
    'ebf96f28b280ea0c057c3319c4c446f3e75b2b11e9e25cec6ba5c583b74b9672',  # R208 P06
    'eb218579981bec3df4ae9a3629c69c3641e5609788f708ccb216cd0a20c9ea89',  # R208 P06
    'af9251bbf48b43b9dfb57844722cb2f40a29a5ebb6e52bba58dc56d2a5bc4f7f',  # R208 P06
    '5c451c9cca209182d9153948fa23ea33d94e43e5d056a315906c1b10fb725b39',  # R208 P06
    '6a41141c32d89a7dad5bd7609acc9ff8537bc9d0d41c33fae5284d4401583267',  # R208 P06
    'b61718486860a7d21839b4d882cc1c0fa53165e65fa828236e9a6423b3f32ca7',  # R208 P06
    'a188d9b08474ac4393e7963d9de3ebd77b2e4cdd3d4767af123c8dcf4e3b91a7',  # R208 P06
    '4cbf4889505c4a7a822a49f87ddc05bc',  # R209 P06
    'f79c292b52098a91288a0830fadbe4a85a0cf743d29dded9b376bd3a71f8ea9d',  # R209 P06
    'b0e5400c28aea8b5353eebae82dbc8cb66fb5d9aef42072fb5a0883998d3cfbf',  # R209 P06
    '634258d9c1bb2498eb8d60b4dc7df43c00707d34cddd21e7622ca6b829222b84',  # R209 P06
    '4cbe5870c1a3aef10f5462abd6ec80ab12e0d0056837e0c897c8af610f06afbf',  # R209 P06
    '5717b3ef42a4f9e9cdbc28a99453d4caaff28ed91fc3f89c639fbaae547fbabc',  # R209 P06
    '5e18ba5cb4d5f5a9751c8518fb187169ce191d8688d8d11cd90e9a9b7e88da48',  # R209 P06
    '50b3dba7a73873b2c07a58c74558abafc8ca75282a3c91bed693d906b330eb39',  # R209 P06
    '49493620a8ef408a999cba9384406410',  # R210 P06
    '0b7e8eaa562258a9f345d161824c6382d1d62039138ffe889420beec1388083c',  # R210 P06
    '39659fc04d95e5294bbed77fc3eb563e166e848ac896bd28e094599fca284bf8',  # R210 P06
    'bd555f1c3be3473818636997ce295a83650028c9c909c275bdf9fb6b9bc8d143',  # R210 P06
    '415438201d927028089dbd37af0334ec1cd5010ef546d09ef3f6d29d6c46e61c',  # R210 P06
    '12c559e74c8b7ccf96d5a086083e13445e4967b14165006207142b87099bd7ee',  # R210 P06
    'f8bf3ad46af44cd4870d24a17e370109',  # R211 P06
    '0b8d4c6d47d19ab5ba9b03f15af9ec0422b1aba1d977fcde19deb22aa7e4a86e',  # R211 P06
    '573901d78905636b9f430f472d24ecfb8e01236bdb2b7ad53e6bc55ec554a724',  # R211 P06
    '3b702fcffa5d89029e3009c366a336685ea857dc6144f18dfc951a8a8d296fbb',  # R211 P06
    'e9377e3119d8dcb6a8b5c539f162f3db4f0b11d4679eaa6b52d8ffe24869216d',  # R211 P06
    'fce075176bff68980fbb1252f08a6f790a45da8382c620cb8a739a20bf117e1c',  # R211 P06
    'ae49f3d3833848b78e3ef358b3d4358c',  # R212 P05
    '0465099a476e009d8a888d4a42ced0c3549cb1e088df528a78565bc06bdf9588',  # R212 P05
    'b1cc8478afbb062a0f7d44a3c3603b33b4066eeeb0a76c10262bb579baf28821',  # R212 P05
    '58a21ff2aad3441a2dedfc0d7b24b6af777d89e8f456cce10204e2c49efc6abe',  # R212 P05
    'e2cbd36e0f4da422a2df21f6c8b46dd5bdeb0d790270ee8717bbc67c21c4442f',  # R212 P05
    'e14b32e64dcf2aa8584b965f42f9d07c69b1b6fde24a2312e87460adc61b525b',  # R212 P05
    '8a516dfd823740188ac90d4c3ca30226',  # R213 P05
    '8cb6b1072d034f8710f04638be8423d308cb15d2833ed75f66a1a02568f38dcb',  # R213 P05
    'a7c0278f093431de8223a02bc7eff40dce0d2f9e58752a4ba5c6f70fb497e218',  # R213 P05
    '27b46897dfadbab11980218ff4c878a7623d5e348e4eb64c984196d26c95a25a',  # R213 P05
    'f35b3bd5186effba73063e5af4ec5c85677ba9a9ec4595e95fb20efffdfc58e9',  # R213 P05
    '0f5118451c40713972d896c5d25c450c6c996abd8d884c3fc446b83e793feaff',  # R213 P05
    'ad659ab05a9949409bcee29df2854e6b',  # R206 P06
    '2b615351cd90c07247ccb72256c6258c3d1e0f3141aa9858cbd8c7d4f942b7d9',  # R206 P06
    'defad8c2b0b40fe0d03e2fc3d9554cb4f672586d0f3d6f8c2d511164d26bc515',  # R206 P06
    '5ba33e74feac14fe3811c16c3cfe9980efabbf6c8171adfab0b8b2e34e08124a',  # R206 P06
    '4ce05bb1e1b247b322a6a182d7c0522ee9b22b9860d3dd7abff613943c52f62e',  # R206 P06
    'ac0e531e8310546edfa99a4e3bf2a2baebe2f3b5478db8a79f911f23e548c1a5',  # R206 P06
    'adb18470c64141baa25257510afda857770c530e390395d5b1498d207df93806',  # R206 P06
    '1a79c41dd1c747d79411e5af53c3a239',  # R207 P05
    'acefb535536f8f2c6cba564e4cbfe513d4acfab1e3c89d531dc48395e2ffc74d',  # R207 P05
    'a2ea52138d458ba7f08781a0ac2f6104416b860feec006fe0ff6d18da4d4fddf',  # R207 P05
    '23e18207d5d6f21cd0785beaf7148ab3c8f73edbf6a1e572d25bba619e12a760',  # R207 P05
    'c716405dd4918f358ccdc1a3db470e521e9115402e199f7c0605d1c727f98b67',  # R207 P05
    'c5ae9a4be2728d4ba7d7575d1f1b766d77d616a25197bbbf43996fc02e9c4b44',  # R207 P05
    '85230210b09a835d7ce006b48a8455d543b5eacd6cd13a51a630a7ff0113955d',  # R207 P05
    '7a1888e3624544b1a3cc72e4b42d64ca',  # R204 P05
    '356afd073b686e2d53fa5a6c32fe67b5e386ae5ab5b391c4f361ed2fcee48ea2',  # R204 P05
    '23ff4c4aae621dffdb410a146bbde7d841bfba9a99e0131d1cccd0c48dd2e877',  # R204 P05
    'dc36966b464445d5a05fbe6410e903e2',  # R205 P06
    'bd7c51a0ad1baec5c20f92c33fca75d0347ae407fd1149a67fbf3783dfde61dd',  # R205 P06
    'fbb3e19abe1d03f6f330081b0850a5166c2fe010786ba1bd665997f630ba716c',  # R205 P06
    'a17d4eb4c2d84c5c8e41404828a867c8',  # R200 P08
    'c6f45e13ff4a1ff955c7c93f2d334ec393d62df9c7686fe00f1b45fbd61cd3f7',  # R200 P08
    'd992b7e5b0d4d7fc36f8acb633525b5165d2455bafa26d66acc6786bd40b4db4',  # R200 P08
    '9e6aed2ef5ea41f48d7871f3f2ef8508',  # R201 P08
    'a120cfd7df3b30eab34360cdd9b8c0d02a75e884d1004bf86cc7137ba90b96a5',  # R201 P08
    '81cfc9846a0d5f7bc1e47348b7ef684e42d0d3d1f70949c413cd70dd87e3b21f',  # R201 P08
    '21dbedaf93ef45e8bf94befd1cbe962d',  # R202 P08
    '062be73b20fbb9473831d9c8234463cf82379c7a8e3e89f0a7d77f716fdccc7c',  # R202 P08
    '3b41db450c3a8653a39d262f52fc99e542044a8bb7256dc948a97611b5f82ddd',  # R202 P08
    '77c40538a335ab60948fa088914ff351e15188ae3ac37ebc4c75c32673d14702',  # R202 P08
    '110e62215cdf518d8793b26da57ede26dd4f7a6db7ef78fb86a7008d2ad88564',  # R202 P08
    'e528a4bb49964ec492d069fc2c9e1cf4',  # R203 P08
    '1900de24aa774b509c470e1c62c4257b58f1913a174b0d8a8c8df5ad73492074',  # R203 P08
    '10f494bd721be1aeb1ecf85a49275087f9ab9545e775934b63c9eeb7d17b8278',  # R203 P08
    '33e012ea26a340a8857d2045870c4929',  # R196 P02
    '6c2375c6c0e0111253d1a607e6307d64c391af1defda10022065903772ff3f85',  # R196 P02
    'cd0235f68d6d93fc7f3ca192b81fe6794d9e36cdc3eacebe3e9534c9262ce82e',  # R196 P02
    '2ed177809d415e115ac1a3ef6ea3323885d9133c9caffca923eb04b1f781a767',  # R196 P02
    'a6b49166a71b120aea4f1f2c236bd1789cae15a0fa7f67a99f4902aa2a466aac',  # R196 P02
    'ee04e67b278044199fdd23634d8350c2',  # R197 P02
    '3e5f37bca52f6805520db4d65881a9282c20367aa8a5d2e35bb719902e963eda',  # R197 P02
    'af7b2bde5e334c8710a1f31078413901cb6025a98524fd14cc6a833bce12d103',  # R197 P02
    'ae0cd5f11d0044e9a1e9e58f6c663f51',  # R198 P02
    '036a8abff776f459abffaccca9ac16836d1461fcf1e3c8d51869b5b78694c185',  # R198 P02
    '91909dc27b183c8dcfec18420bfac643e5a56c51b3345902bfe62afffc4f8c75',  # R198 P02
    'bcf01d160cc8a90e2ac11b5b6ae190ddfe1876233aa1cb7a0c2949aa95f4074a',  # R198 P02
    '2e1f5a1147e555ae8c4a8eba0262aa56a0b1ec87b215240c6066787f33d098ed',  # R198 P02
    '2d68db13d0704526deee00fda2bd428f5cb5b5e80ae21a36ba7b694dc41cbdd9',  # R198 P02
    'd1192cee8ee2409fb39128834213f875',  # R199 P02
    'fb82e5b0b03117bd18c2f3bbe5579a7e01074e1cc12ee1e1c9526ba7c8cd6499',  # R199 P02
    '95f13af5eee183e189716bc95f1e228a80b27ab0b78f5d3ed0950adfa73269fb',  # R199 P02
    'bb190385cf0a1df5b67f4c8c69262c0ea804f1a67578be53171da538f9dc80f6',  # R199 P02
    '15e496673850af5cbc6ddfa1fd99ed598e8f484f66d6eb2b37cf6cc83ed09cd9',  # R199 P02
    'dc4fa209f04f42f4b3864dbbbf8a9ad2',  # R191 P01
    '5026fdc3537b4cefc63c6865c16dd585bf5d9b6167127b5be6e5ec881f318a84',  # R191 P01
    '88628f34421cdfd6f8eadf98151cfda3d156130876a536cd01ba54e85ce5bdf7',  # R191 P01
    '3304e66d611b42ec844a69dfe320a6aa',  # R192 P01
    '19d139c447842bcc5540506f1be911dc632203f6c529b456c4a4498f56d37255',  # R192 P01
    'afaaeb3f39f5c60ca5e83d588fb182f676a71ad416785147f2b9581b31421bb8',  # R192 P01
    '44202b7568664f698804f2e80649f95a',  # R193 P01
    '66ef8d267ceee8f062b40b4a1aa12495fc9d55e4ccd918d2e7668c879d632d14',  # R193 P01
    '545a57ab7bd46e9ade8250a5dea3128118c932d0749c2e239e9f5c2b9d73faa6',  # R193 P01
    '74bbe908a37346b2b1f3a85ace69020e',  # R194 P01
    'a96b798ca80aa97416905479193ae0f2bb0d1b71d978a7a21b3fb34e717dba6f',  # R194 P01
    '8bb6fc20f218e5641623d1335850a2140f61eb0b40f1560b65ccd29d9cf26108',  # R194 P01
    '0716b512fe7b74e9b8494ceeb967340e9adce0113f43b780a813c78f24f79a77',  # R194 P01
    'f78f729c942beaf075cca9d7879f6503e3b6c5d574e92d585791e2b641405869',  # R194 P01
    'e1bc29592d7648a2aaa98302107bbffe',  # R195 P01
    '1328eeb9186bd36a8857f7a6b8302dca0a336f72070da7fc45a4049d320794e3',  # R195 P01
    '0466061ea66470adb5700dbbb38b3abd5c5242b66acb841d9ebfecc10c4ab2cb',  # R195 P01
    '20c42e2b5426dd3d4499d65985f2e1bbec5540b71e3b53cbe0a3abd1c0a2fc25',  # R195 P01
    'd6b0dea7729fb717937c5c0fd86f348bded06956e7b8e92cac9b3a95894cb295',  # R195 P01
    # R185 engr3frontpart
    'b942ffc366194425833ca94ae22e27b2',
    '6649a0d6fccec89a5ad24577c9936240f6757e5a9b1baa7639db6018bb8c6d01',
    '55ce39499ea89823eb2f82fec96179af8f5bd68978ee7b57940a8fae52c26ef1',
    '4af096e1a584f1ffa7411fb953e61e19de07a2954e0e170633518a800b17ba60',
    '1cd5a647295cba9a1aa26f17e1232e0f925bcfa638020ebb78213af502112b64',
    # R186 engr3frontdrawing
    '57aa739e276b40eabf963e92c111d1a3',
    '5193eff9bca898d3293ed0413895d8067a6679af10beef6003beac0eb8f6e82d',
    '5a46f4bc6394180ff703cef2d70e60df9db76953bea7b4465cbd5babbdaf119c',
    '7e8d275da23c344d6c2dc2586637ed9b0946a0b0bfefd171d8e9dd5df1d3fac4',
    'da071fa126e77b8e80c9c2399ed4709aa437b070150ecae672eafb0081b1c301',
    # R189 engr3rearpart
    '83aeadb2ad554ebdb9d12893b7355f48',
    '0763c7468ead395794d016bcd6776abee8a8b6f927584e4ed2b5ca2b8a66aadd',
    '6e05b9a642eba1ab5cf51bd944595b1d7ce510dd4b443fcb1587ded0f3e5236c',
    '05d38cb884b82c507886d2aa189fc11867f0f0475b45db258950259c23f73927',
    'ac3f25d7c57e648698b5ff28b37539382faf0c731931698046819d474db3dac2',
    # R190 engr3reardrawing
    'fac4e315b1e44c558e5db3e2ec3d5f45',
    '0704df8400efc7e253c5b56dc98b9e49cbb451e6869b1d81e47c42695195a32c',
    'e68f83c8fad3840f554cbdad60c4bdcde030e07e2ef867796388626fe20bf282',
    '3fad34394bc91704b58a109d070895d20f9b66a1b76c4a05de3a3cc3fab9aed5',
    '7dc1556bcfa97f1193c3dbfcbeceb8fcb66f28e324ad534b75c96c86520d6601',
    # R159 engarcslotpart
    'dbeb9163b3a941509232297d62b733cb',
    '65073d1195ae7c41627069701b776108c1386b0030c4acd2ac49dce1c67e924f',
    '63f2cbb9bb32aedad55065d0357bf6efac5f35fdcec7c257ca8695613a3b6e75',
    '6b778bbd2ec1a3fcd7833d008a6abbcad6de9d3315260665242fb613813bf2a3',
    '79f59de4acb260016da2c17d73feef61a0f70a2243e7f5588d00ac533d5bec3b',
    # R160 engarcslotdrawing
    'cd61f6050c0342688fb148b5839f91e7',
    '1f4ece6b5ce1f393d1c5e8d677c42c8a07514744a9dfd35c5d971068bdea1ca9',
    '398bb2b87c36ed6abd445a13018c440a3ca8740ee797509e99b569783fa82b60',
    '1162fde3a898ce58e3dc9d239ad9fbbe25dd273569d76e18486cbfa5cb4d9357',
    '4fb25545242ab6ee48fa16362ba66c53eec50eeb9a7f21e3414e7ad2b532ca4c',
    # R177 engnotchpart
    '09103ffe68b047b29915897d8f034e4c',
    '2b7535d7db45fbb0d78774c3cc9b1e2f9a5b932cf09c6810101345cf372f874b',
    '2d7a69cb1f436f3bab42928c591cf40d8d826bceee3031f7fcc31bf10e6f99dc',
    '5ca838b339c54fc8341705fe50eb2537d28c120773dac8fea60f1f6b683ccf62',
    '732c3e28c86848fd3ce9e25cf6c8662e837ea0a754b200e235e159afdd762fe0',
    # R179 engnotchdrawing
    '7301d546e6284c978ef8a5d133143183',
    'b76f2cff2f47b97f04231e1a65d6631795afb164de7e19f1a4864b2d02289a79',
    'd0003369a1b9a96bbb217fca5f5e414e1d8cbb9d6b81f28bb9668ee7b856eab8',
    '8df7ce9c747d566079badb33d66025956220b5c0cd94ec3fffdedaffa45557a0',
    '126e5e4795cd468b9b5146f478eb9bc43455a6b4203030d0e94a0a1f79b132fa',
    # R182 engr3frontpart
    'c247640781ae419e80ea997373b3bd23',
    '3fede8dea32a894a1b12230851d313f51869ab037a721657aa8b9e056b4738b8',
    '28976aed09abb004ed16c9380c8f5e36911b0ca704df6ecffaf549c1fd7c9634',
}
SLOT_MODE=re.compile(r'(?<![a-z0-9])('+'|'.join(SLOT_MODES)+r')(?![a-z0-9])',re.I)
IDENTIFIER=re.compile(r'(?<![a-f0-9])(?:[a-f0-9]{64}|[a-f0-9]{32})(?![a-f0-9])',re.I)

def load():
    with (DOC/'V1Matrix.csv').open(encoding='utf-8',newline='') as f:
        reader=csv.DictReader(f)
        if reader.fieldnames!=FIELDS:
            raise ValueError('schema')
        return list(reader)


def scope(rows):
    text=json.dumps([[r[k] for k in SPEC] for r in rows],ensure_ascii=False)
    return sha256(text.encode()).hexdigest()


def require(ok,reason):
    if not ok:
        raise ValueError(reason)


def digest(value,size=64):
    return re.fullmatch('[a-f0-9]{'+str(size)+'}',value) and len(set(value))>1


def check_origin(record,where):
    # Only inspect provenance. Expected results and comparison notes may
    # legitimately cite the reference sheet or discuss a rejected preview.
    code=where[0] if isinstance(where,tuple) else where
    for field,value in record.items():
        if not (field in ('证据版本','测试证据','运行编号','证据文件','模式','mode','scope','runId','log')
                or field.lower().endswith('sha256')):
            continue
        if not isinstance(value,str):
            continue
        ids=IDENTIFIER.findall(value.lower())
        require(not NON_RELEASE_SOURCE.search(value) and NON_RELEASE_RUNS.isdisjoint(ids)
                and NON_RELEASE_HASHES.isdisjoint(ids),(where,field,'diagnostic or reference evidence'))
        require(all(FINISH_MODES[m]==code for m in FINISH_MODE.findall(value.lower())),
                (where,field,'isolated finish evidence'))
        require(SLOT_SHORT_IDS.isdisjoint(ids) and
                all(SLOT_MODES[m]==code for m in SLOT_MODE.findall(value.lower())),
                (where,field,'isolated slot evidence'))


def verify_record(row,passed):
    """A promotion requires a hashed, sanitized per-case record under source control."""
    code=row['ID']
    for key in ['构建commit','安装包SHA256','DLL_SHA256','验收记录SHA256']:
        require(row[key]!=UNKNOWN,(code,key))
    require(row['证据版本'].startswith('安装版/') and row['测试证据'] not in ('—',UNKNOWN),code)
    path=DOC/'V1Evidence'/(code+'.json')
    require(path.is_file() and not path.is_symlink(),(code,'missing audit record'))
    raw=path.read_bytes()
    require(sha256(raw).hexdigest()==row['验收记录SHA256'],(code,'record digest'))
    data=json.loads(raw)
    require(isinstance(data,dict),(code,'audit format'))
    for key in ['ID','样件编号','构建commit','安装包SHA256','DLL_SHA256','证据版本','测试证据']:
        require(data.get(key)==row[key],(code,key))
    require(data.get('SOLIDWORKS')=='2021 SP5.1',(code,'revision'))
    check_origin(data,code)
    proofs=data.get('逐项证据',{})
    require(isinstance(proofs,dict) and set(proofs)==passed,(code,'proof coverage'))
    for key,proof in proofs.items():
        require(isinstance(proof,dict) and proof.get('结论')==row[key],(code,key))
        for field in ['运行编号','预期','实测','证据SHA256']:
            value=proof.get(field)
            require(isinstance(value,str) and value.strip() and value not in ('—',UNKNOWN),(code,key,field))
        require(digest(proof['证据SHA256']),(code,key,'proof digest'))
        check_origin(proof,(code,key))
        if row[key]=='审定不适用':
            reason=proof.get('审定理由')
            require(isinstance(reason,str) and reason.strip() and reason!=UNKNOWN,(code,key,'missing rationale'))
    for entry in ('SLDDRW','SLDPRT'):
        if entry+'关联' in passed:
            require(entry in passed and proofs[entry]['运行编号']==proofs[entry+'关联']['运行编号'],
                    (code,entry,'association mismatch'))
    if {'SLDDRW','SLDPRT'}<=passed:
        require(proofs['SLDDRW']['运行编号']!=proofs['SLDPRT']['运行编号'],(code,'entry reuse'))


def check_result(row):
    code=row['ID']
    state=row['状态']
    origin=row['证据版本']+' '+row['测试证据']
    require(all(SLOT_MODES[m]==code for m in SLOT_MODE.findall(origin.lower())),(code,'slot mode'))
    require(all(FINISH_MODES[m]==code for m in FINISH_MODE.findall(origin.lower())),(code,'finish mode'))
    if row['证据版本'] in SLOT_HISTORY:
        expected,stamp=SLOT_HISTORY[row['证据版本']]
        raw=json.dumps(row,ensure_ascii=False,sort_keys=True).encode()
        require(code==expected and sha256(raw).hexdigest()==stamp,(code,'changed slot short run'))
    else:
        require(SLOT_SHORT_IDS.isdisjoint(IDENTIFIER.findall(origin.lower())),(code,'slot short run reused'))
    for key in PROVENANCE:
        if key.endswith(('commit','SHA256')):
            require(row[key]==UNKNOWN or digest(row[key],40 if key.endswith('commit') else 64),(code,key))
    version=row['证据版本'].split('/')
    pair=row['安装包SHA256'],row['DLL_SHA256']
    if version[0] in PACKAGES:
        require(pair==PACKAGES[version[0]],(code,'package mismatch'))
    if version[0]=='探针':
        require(len(version)==3 and row['探针SHA256']!=UNKNOWN and
                row['探针SHA256'][:8].upper()==version[1] and pair==(UNKNOWN,UNKNOWN),
                (code,'probe build mismatch'))
    for key in GATES:
        options={'待验','部分','失败','已通过'}
        if key in HUMAN:
            options.update(['待人工验收','验收中'])
        if key in CLOUD:
            options.add('待研发云验收')
        if key=='几何':
            options.add('参考')
        if key in ('贯穿','深度','余厚','俯视','背视','剖面','局部视图') and key not in row['视图要求']:
            options.add('审定不适用')
        require(row[key] in options,(code,key))
    passed={k for k in GATES if row[k] in ('已通过','审定不适用')}
    if passed:
        verify_record(row,passed)
    else:
        require(row['验收记录SHA256']==UNKNOWN,(code,'stale audit'))
    if passed or any(row[k] in ('部分','失败','参考') for k in GATES):
        require(all(row[k] not in ('—',UNKNOWN) for k in ('证据版本','测试证据')),(code,'missing evidence'))
    native=set(NATIVE)<=passed
    human=set(HUMAN)<=passed
    require(native or not (passed.intersection(HUMAN) or any(row[k]=='验收中' for k in HUMAN)),(code,'early signoff'))
    require(human or not passed.intersection(CLOUD),(code,'early pilot'))
    if any(row[k]=='失败' for k in GATES):
        expected='失败'
    elif not native:
        expected='部分通过' if passed or any(row[k]=='部分' for k in GATES) else '未开发'
    elif not human:
        expected='待人工验收' if passed.intersection(HUMAN) or any(row[k]=='验收中' for k in HUMAN) else '原生通过'
    else:
        expected='已通过' if set(CLOUD)<=passed else '待研发云验收'
    require(state==expected,(code,state,expected))


def check(rows):
    refs=set()
    for r in rows:
        require(list(r)==FIELDS and all(isinstance(v,str) and v.strip() for v in r.values()),'row schema')
        require(re.fullmatch('[A-Z][0-9]{2,3}',r['ID']) and r['状态'] in STATES,r['ID'])
        refs.update(r['来源'].split())
        check_result(r)
    require(len({r['ID'] for r in rows})==len(rows) and scope(rows)==SCOPE,'scope change or duplicate ID')
    require(scope([r for r in rows if r['ID'] not in SLOT_CASES])==BASE_SCOPE,'changed original scope')
    benchmarks=(ROOT/'docs/PlateBenchmarks.md').read_text().splitlines()
    for case in ('TC-SLOT-02','TC-SLOT-03'):
        require(case in refs and '## '+case in benchmarks,'missing case '+case)
    for prefix,path in SOURCES.items():
        lines=path.read_text().splitlines()
        for i,s in enumerate(lines,1):
            if not s.startswith('|') or s.startswith('|-') or (i<len(lines) and lines[i].startswith('|-')):
                continue
            require(prefix+str(i) in refs,'unmapped table row '+prefix+str(i))
    return Counter(r['状态'] for r in rows)


def render(rows):
    counts=check(rows)
    out=['# V1 全量验收矩阵','',
         f'[目标、证据和里程碑](V1Scope.md) · [完整 {len(FIELDS)} 列 CSV](V1Matrix.csv)','',
         f'共 {len(rows)} 项。'+'，'.join(f'{k} {counts[k]}' for k in STATES)+'。行数包括独立样件与专项检查，不代表功能完成率。','',
         'D 为历史安装包，C 为先行包。参考和探针仅供定位。基线 commit 指首次台账或参考源，不能代替构建 commit。待核表示没有可靠绑定。两入口分别记录运行和原生关联。完整字段和哈希见 CSV。通过项的运行编号见对应验收记录。','',
         'P02 的“水平 6，竖向 3”按参考页的 Y、Z 坐标读。安装版 A-A 剖视将 Y 投到竖向、Z 投到横向，须竖标 6、横标 3。两者都要核对斜边端点及方向。']
    for m in sorted({r['里程碑'] for r in rows}):
        out+=['','## '+m,'','|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|','|---|---|---|---|---|---|---|---|']
        for r in rows:
            if r['里程碑']!=m: continue
            links=' '.join('U' if v=='U' else f'[{v}](PlateBenchmarks.md#{v.lower()})'
                           if v.startswith('TC-') else f'[{v}]({SOURCES[v[0]].name if v[0]!="E" else "../examples/README.md"}#L{v[1:]})'
                           for v in r['来源'].split())
            seen='、'.join(k+('失败' if r[k]=='失败' else '') for k in GATES
                          if k not in ('SLDDRW','SLDPRT') and r[k] in ('部分','失败')) or '—'
            entries=r['SLDDRW']+' / '+r['SLDPRT']
            out.append('|'+'|'.join([r['ID'],r['类型'],r['预期'],entries,seen,r['证据版本'],r['状态'],links])+'|')
    return '\n'.join(out)+'\n'


if __name__=='__main__':
    rows=load()
    path=DOC/'V1Matrix.md'
    content=render(rows)
    if sys.argv[1:]==['--write']:
        path.write_text(content)
    elif content!=path.read_text():
        raise SystemExit('matrix projection out of date')
    print(len(rows),check(rows))
