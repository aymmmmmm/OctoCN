-- ID + complete English text. Keep historical variants in the original lookup.
local cn570Quests={
    title={
        [42006]={"Searching for Archaeologist Evenpike","寻找考古学家埃文派克"},
        [41813]={
            "Balor's Own Moonshine",
            "巴洛特酿私酒",
        },
    },
    objective={
        [109]={
            "Talk to Gryan Stoutmantle.  He usually can be found in the stone tower on Sentinel Hill, just off the road, in the middle of Westfall.",
            "去和格里安·斯托曼谈一谈。他通常在哨兵岭的石塔里，那座塔就在西部荒野中部的路边。",
        },
        [212]={
            "Kill a Cold Eye Basilisk, get a Chilled Basilisk Haunch, and return it to Angus Stern in the Blue Recluse.$B$B<You must not release your spirit to succeed in this quest.>",
            "杀死一只冷眼蜥蜴，取一块冷蜥蜴肉并把它带给“蓝色隐士”旅店里的安古斯·斯特恩。$B$B<要完成这项任务，你不能释放灵魂。>",
        },
        [325]={
            "Bring Morbent's Bane to Sven in Duskwood.",
            "把摩本特的克星带给暮色森林的斯温。",
        },
        [1116]={
            "Bring 10 Specks of Dream Dust to Krazek in Booty Bay.  Dream Dust is gathered from the dragon whelps of the Swamp of Sorrows.",
            "为藏宝海湾的克拉兹克收集10份梦境之尘。你可以从悲伤沼泽的雏龙身上获得梦境之尘。",
        },
        [8240]={
            "Destroy any one of the Hakkari Bijous found in Zul'Gurub at the Altar of Zanza on Yojamba Isle.  When done, speak with Vinchaxa nearby.",
            "在尤亚姆巴岛的赞扎祭坛上，销毁任意一枚你在祖尔格拉布找到的哈卡莱宝石，然后与祭坛附近的温卡萨谈一谈。",
        },
        [40368]={
            "Collect 6 Sprigs of Auribloom and bring them back to Denalah Silverpoint at Hawk's Vigil.",
            "收集6根魔镜花茎，交给鹰守堡的德纳拉·银点。",
        },
        [40474]={
            "Deliver the Harvester Blueprint to Maltimor Gartside at the Gartside Plot in Westfall.",
            "将收割机器人蓝图交给西部荒野加特赛德地块的马尔蒂莫·加特赛德。",
        },
        [40781]={
            "Inquire about Greatfather winter from the Dwarf Storyteller, the Goblin Storyteller, and the Ice Troll Storyteller for Mulin Snowbeard in Winter Veil Vale.",
            "替冬幕谷的穆林·雪须分别向矮人说书人、地精说书人和冰巨魔说书人打听冬天爷爷的事。",
        },
        [40953]={
            "Collect 20 Vials of Blood from the Greymane loyalists around Dryrock Valley for Moranna Rosenberg at the Hollow Web Cemetary in Gilneas.",
            "从干岩谷一带的格雷迈恩效忠者身上收集20瓶鲜血，交给吉尔尼斯空网墓地的莫拉娜·罗森伯格。",
        },
        [41562]={
            "Thaldon Thunderbrew in Ratchet needs fifteen bundles of Yellow Hops.",
            "棘齿城的索尔登·雷酒需要十五捆黄色啤酒花。",
        },
        [41564]={
            "Thaldon Thunderbrew in Ratchet needs ten bundles of Stout Hops.",
            "棘齿城的索尔登·雷酒需要十捆浓郁啤酒花。",
        },
        [41634]={
            "Enchantress Magilou requires her almanach and eight pieces of residue from the invading elementals in her tower in western Northwind.",
            "女巫玛琪露需要她的年鉴，以及8块从入侵的元素生物身上取得的残渣。去她位于北风领西部的塔里寻找这些东西。",
        },
        [41639]={
            "Bring the Witch of Northwind her ingredients to her house in northern Northwind.",
            "把北风的魔女需要的食材送到她位于北风领北部的家中。",
        },
        [41661]={
            "Slay 9 Amberpaw Gnolls and return to Lion's Watch.",
            "杀死9只黄爪豺狼人，然后返回狮子岗哨。",
        },
        [41673]={
            "Enter the cave by the shore and slay Grrblga, return her pearl to Henry by the dock.",
            "进入岸边的洞穴，杀死格勒布加，把她的珍珠带给码头边的亨利。",
        },
        [41689]={
            "Collect ten Grimmen Greens for the injured duck at Grimmen Lake in Northwind. Don't forget to bring a bandage for its wound!",
            "在北风领的格里门湖为受伤的鸭子收集十份格里门野菜。别忘了带上绷带给它包扎伤口！",
        },
        [41691]={
            "Gather the needed ingredients for the Witch of Northwind at her house in the Witch Coven.",
            "为住在女巫集会所的北风的魔女收集她需要的材料。",
        },
        [41784]={
            "Pay Nizzle 100 Gold for the luxury to buy his fruitcakes.",
            "向尼兹尔支付100枚金币，获得购买他的水果蛋糕的资格。",
        },
        [41800]={
            "Lay 10 Wandering Souls, and 10 Displaced Ancestors to rest for Dorthas Read near the northern entrance of Grim Reaches.",
            "为冷酷海岸北入口附近的多萨斯·瑞德安抚10个流浪的灵魂和10个流离失所的先祖，让他们得以安息。",
        },
        [41813]={
            "Find the crate of moonshine at Vander Farmstead and return it to Olmir Halfhorn.",
            "在范德农场找到一箱私酒，交给奥尔米尔·半角。",
        },
        [42006]={
            "Search for Archeologist Evenpike inside Frostmane Hollow in Dun Morogh.",
            "在丹莫罗的霜鬃谷内寻找考古学家埃文派克。",
        },
        [42091]={
            "Bring news of the victory at Nendis to Tyrande Whisperwind.",
            "把奈迪斯大胜的捷报带给泰兰德·语风。",
        },
        [50318]={
            "Bring festive Egg Nog to 15 moonkins to make them warm.",
            "给15只枭兽送去节日蛋奶酒，让它们暖和起来。",
        },
        [50326]={
            "Acquire Thunderbrew Lager from Grimbooze Thunderbrew in Westfall or Innkeeper Karakul in Swamp of Sorrows for Grizzlore.",
            "从西部荒野的葛瑞姆·雷酒或悲伤沼泽的旅店老板卡拉库尔那里取得雷霆啤酒，交给格里兹罗。",
        },
        [55221]={
            "Delve into the Stockades and find information on Martin Corinth. Report your findings to Mathias Shaw.",
            "深入暴风城监狱，寻找有关马丁·柯林斯的信息，然后向马迪亚斯·肖尔报告调查结果。",
        },
        [60010]={
            "You're pretty sure Reas wants you to bring 30 Bloodpetal Sprouts to her in Gadgetzan.",
            "你很确定瑞亚斯想让你带30株血瓣花苗到加基森交给她。",
        },
        [60072]={
            "Slay 15 Witherbark Soothsayers and 30 Vilebranch Scalpers. Return to Drakin in Aerie Peak, when done.",
            "杀死15个枯木占卜者和30个邪枝割颅者，然后回到鹰巢山向德拉金·快斧复命。",
        },
        [60130]={
            "Ask around Goldshire for an expert in magic to examine the Dirty Old Ring.",
            "在闪金镇打听哪位魔法专家能帮你检查那枚肮脏的旧戒指。",
        },
        [80315]={
            "Inspect Applebough and help him grow back his fruit. Speak with a nearby druid to find out Applebough's ailment.",
            "检查苹果树，帮助他重新结出果实。和附近的德鲁伊谈谈，弄清苹果树得了什么病。",
        },
    },
    story={
        [45]={
            "Upon further searching the area, you find webbed footprints leading east along the shore of Stone Cairn Lake.  In the distance to the east, you can just barely see a Murloc village.$B$BPerhaps Rolf's fate ended there...",
            "进一步检查这个地区之后，你发现有蹼状的脚印沿着石碑湖岸一直向东延伸。在东边远处，你隐隐约约看见有一个鱼人的村落。$B$B也许罗尔夫就在那儿丧了命……",
        },
        [325]={
            "Here is the weapon against the fiend of which you spoke.  You're all ready, $n.  Best of luck to you, and I look forward to your tale of glory!",
            "拿着，这就是对付你所说的那个恶魔的武器。一切都准备好了，$n。祝你好运！我期待着听你讲述胜利的故事！",
        },
        [1097]={
            "There's a dwarven weaponsmith in Stormwind, Grimand Elmore, who sent word that he needs help with a delivery.  I believe he wants a package sent to his homeland in the north.$B$BYou have a sturdy pair on you!  So if you're interested in some legwork then speak with Grimand.  We could use you down here, but we must also keep our ties strong with the dwarves.$B$BYou can find Grimand Elmore at the weapon shop in the Dwarven District of Stormwind, in the northeast section of town.",
            "暴风城里有位名叫格瑞曼德·艾尔默的矮人铸剑师，他需要有人帮忙送一份东西。据我所知，他想请人把一个包裹送回北方的故乡去。$B$B你这双腿看起来挺结实！要是愿意跑一趟，就去找格瑞曼德谈谈吧。我们这儿的确很需要你，但我们也得加强与矮人盟友们的联系。$B$B你可以在暴风城东北部矮人区的武器店里找到格瑞曼德·艾尔默。",
        },
        [1274]={
            "Excuse me, $g sir : madam;. Bishop DeLavey asked me to approach adventurers that might be able to help him with a delicate matter.$B$BIf you could quietly head to Stormwind Keep and speak to him at your earliest convenience, I'm sure he would appreciate your help. Again, please be discreet. It is a matter of some importance.",
            "打扰一下，$g先生:夫人;。德拉维主教要我找几位冒险者，帮他处理一件棘手的事。$B$B如果你能尽快悄悄地去一趟暴风要塞，和他谈谈，我想他一定会非常感激你。再提醒你一次，请务必保密。这件事很重要。",
        },
        [8308]={
            "To Whom It May Concern:$B$BIf you're reading this, I'm either dead or soon to be dead. It's hard to say. Most of the crew is dead anyhow.$B$BFound information about a Titan. Great battle between him and an Old God. Yes, a bona fide Old God. Found ancient tunnel leading to Ahn'Qiraj. Taking it.$B$BTake this letter to my old camp. Make sure my monkey is getting adequate food, water, and hugs.$B$B-Brann Bronzebeard, Explorer Extreme$B$BP.S. Watch out for crazy Old God worshipping night elf.",
            "致此信的读者：$B$B当你读到这儿时，我可能已经死了，也可能很快就会死去，这很难说。总之，大部分人都已经死掉了。$B$B我已经找到了有关一位泰坦的信息。他和一个上古之神展开了一场激战。是的，上古之神。我还找到通往安其拉的古老隧道。我打算从这条隧道过去。$B$B将这封信带回我的营地，保证我的猴子有充足的食物和水，记得多抱抱它。$B$B- 布莱恩·铜须，探险特派员$B$B附：小心那个疯狂崇拜上古之神的暗夜精灵。",
        },
        [8400]={
            "The Silverwing Sentinels are at war with the Warsong Outriders due to the destruction the Orcs are causing to the forest.  There are, however, more reasons to defend this particular forest than plain love for nature.$B$BThe forest forms a strategic barrier that makes Ashenvale defendable against a large-scale attack.  Without it, Astranaar would last a day or two before being annexed to the Barrens.$B$BDo your part in fighting the Warsong Outriders, $n!  For the Alliance!",
            "兽人正在破坏这片森林，银翼哨兵因此与战歌前锋交战。当然，我们保卫这片森林，也不只是出于对大自然的热爱。$B$B这片森林是抵御大规模进攻、保卫灰谷的天然屏障。要是没有它，阿斯特兰纳恐怕一两天内就会被并入贫瘠之地。$B$B为对抗战歌前锋出一份力吧，$n！为了联盟！",
        },
        [41032]={
            "Enter, my child. You are welcome here amongst the restless dead. You likely know of the gifts we bestow upon our followers, so I shan't speak of it further.$B$BI chose to be a worgen, and have found much more power and knowledge in the curse than I ever did the life I left behind. Now I assist Lady Moranna with her research, which has sadly come to a stalemate. The venom I require comes from the Hollow Web spiders just to the east of this cemetery. It will be crucial for our new recruits to overcome the pain of their transition. Gather me ten vials. That should be enough.",
            "进来吧，我的孩子。在这些不得安息的亡者中间，你是受欢迎的。你大概已经知道我们赐予追随者的恩惠，我就不再多说了。$B$B我选择成为狼人，从这诅咒中得到的力量和知识，远比过去一生中得到的还多。现在我正协助莫拉娜女士进行研究，可惜研究陷入了僵局。我需要这座墓地正东边那些空网蜘蛛的毒液。它能帮助新成员熬过转化时的痛苦，至关重要。替我收集十瓶吧，应该就够了。",
        },
        [41642]={
            "When the logging camp northeast of here was raided by the foul Defias, the lumberjacks were quick enough to escape mostly unharmed. My father and I tend to those injured here in his warehouse, since there is no other place for them to stay for now. Still, while there are many familiar faces among them, one of his good friends Christoph working at the camp hasn't shown up yet, neither here nor in Ambershire.$B$BChristoph has a young son, and I'm afraid the worst has come to pass. Please, do me this favor, and search for him. Maybe he has hidden himself somewhere near the camp...",
            "东北边的伐木营地遭到了可恶的迪菲亚强盗袭击。伐木工们逃得快，大多没受什么伤。伤员们暂时无处可去，我和父亲就在他的仓库里照料他们。人群里有许多熟悉的面孔，可父亲的好友克里斯托弗也在营地干活，他却既没来这里，也没在安伯郡露面。$B$B克里斯托弗还有个年幼的儿子。我怕他已经遭遇了不测。求你帮个忙，去找找他吧。也许他就藏在营地附近的什么地方……",
        },
        [41645]={
            "In the lands of Khaz Modan, just past the icy mountain range, the dwarves of Ironforge are in constant strife with their estranged brethren, the Dark Iron. These dwarves call the volcanic Blackrock Mountain their home and are known for their rigorous mining operations inside its blackened caves. Much to the Alliance's dismay, they do not achieve this by themselves, but through ruthless and unforgiving slavery. Major Birkton informed me of their recent insurgence into Northwind - a foreboding turn of events.$B$BShould the possibility of them abducting Northwind citizens for slave labor exist, then we have to investigate it. Travel to Sherwood Quarry to the northeast and gather intel about our current investigation.",
            "翻过冰封的山脉就是卡兹莫丹。在那里，铁炉堡的矮人和他们早已反目的同胞黑铁矮人冲突不断。黑铁矮人定居在黑石山这座火山中，以在焦黑的洞穴里大规模采矿而闻名。令联盟痛心的是，干这些活儿的并非他们自己，而是遭他们残酷奴役的人。伯克顿少校告诉我，他们最近又侵入了北风领。这可不是什么好兆头。$B$B只要他们有可能掳走北风领的居民充当奴工，我们就必须查个水落石出。前往东北方的舍伍德采石场，搜集与此事有关的情报。",
        },
        [41662]={
            "One might assume that traveling from Stormwind to Northwind would be a blissful endeavor, a mere walk in the park—anything but fleeing from a pack of bloodthirsty, drooling gnolls.$$BSince the King embarked on his diplomatic mission, conditions have only worsened. It is inconceivable that we cannot rely upon our own guards! We were compelled to raise a militia from among the common folk. It is truly tragic.$B$BBah, yet those blasted, greedy swine from the House of Nobles still extend their hands to demand taxes. I—pardon my outburst. On my way here, my prized ring slipped from my finger as I fled from imminent peril!$B$BMy merchandise is lost, so be it. But I cannot, in good conscience, part with that ring; it is a treasured family heirloom. It must have fallen into one of the leaf piles on the Merchant's Highroad. Would you be so kind as to retrieve it for me?",
            "从暴风城到北风领，本该是趟轻松愉快的旅程，就像在公园里散步。谁能想到，竟会被一群嗜血的豺狼人追得落荒而逃！$B$B自从国王出使以来，情况就越来越糟。我们竟然连自己的卫兵都指望不上！不得不从平民中招募民兵，真是悲哀。$B$B呸，贵族院那群贪得无厌的蠢猪倒还好意思伸手收税。我……请原谅我一时失态。来这里的路上，我只顾着逃命，心爱的戒指竟从手指上滑落了！$B$B货物丢了就算了。可那枚戒指是珍贵的传家宝，我实在舍不得。它一定掉在商旅之路的某堆落叶里了。能请你帮我找回来吗？",
        },
        [41673]={
            "Out to slay some murlocs, adventurer? Theresa and I were just enjoying a chat until a few seconds ago, when we heard noises coming from across Grimmen Lake. It was a giant murloc barking at the others at the lake shore! I say \"bark\" because we didn't really understand what it was saying. I think it's supposed to be their alpha or something—I don't know much about murlocs.$B$BAnyway, Theresa noticed that it was carrying a huge amber pearl—the size of her head, she claims! If you venture into that cave and defeat it, could you bring the pearl back to me? I would like to offer it as a gift to her. She has been a great friend... and more to me, and I would like to show her that properly.",
            "冒险者，你是来杀鱼人的吗？刚才我和特蕾莎正聊得高兴，突然听见格里门湖对岸传来一阵吵闹声。原来有个巨型鱼人正在湖边冲着其他鱼人吼叫！说是吼叫，是因为我们根本听不懂它在说什么。我猜它大概是那群鱼人的头领吧，我对鱼人也不太了解。$B$B总之，特蕾莎注意到它带着一颗巨大的琥珀珍珠。她说那颗珍珠有她的脑袋那么大！如果你进了那个洞穴，打败了它，能把珍珠带回来给我吗？我想把它送给特蕾莎。她一直是我最好的朋友……对我来说，她还不只是朋友。我想让她明白我的心意。",
        },
        [41705]={
            "<The woman lies almost motionless before you. Her emaciated body is a horrid sight, accompanied by raspy and irregular breathing. Tightly clasped in her bony hand is a lump of clay, crudely formed into a human shape. Right next to it, primitive symbols are drawn into the thick layer of dust on the church ground. From what you can decipher, they depict two humanoids, one larger than the other. A line connects the figures to another drawing, an uneven circle on a curve; below it, many crosses frantically scattered in the dust. You remember a cave barely visible on the hill overlooking the desolate battlefield.$B$BIt is clear to you that she will not survive for long. Perhaps you can find something in that cave to soothe her last moments.>",
            "<那个女人躺在你面前，几乎一动不动。她瘦得令人心惊，呼吸粗哑而断断续续。她骨瘦如柴的手里紧攥着一团粗略捏成人形的黏土。教堂地上积着厚厚的灰尘，就在她手边，尘土上画着一些简陋的符号。你依稀辨认出两个一大一小的人形。一条线把他们与另一幅图连在一起。那是一段弧线上歪歪扭扭的圆圈，下方凌乱地画着许多十字。你想起俯瞰那片荒凉战场的山丘上，隐约有个洞穴。$B$B她显然已经撑不了多久了。也许你能在那个洞穴里找到什么，让她在生命的最后一刻得到些许安慰。>",
        },
        [41799]={
            "That good-for-nothing Finnigan! I swear, someday one of his escapades will be the end of him. You see, not long ago a group of SI:7 agents gathered at the docks. Apparently, from what we could overhear, they were on their way to complete a dangerous mission on the island just off the coast of Westfall. Balor is its name. That island has been drenched in a never-ending thunderstorm even well before we settled here in Davenburg. Kul Tiras has been in contact with Balor and its people in the past, so the place is not unknown to us.$B$BBe that as it may, Finnigan, our local hydromancer, actually volunteered in helping the SI:7 with their assignment on Balor and is now with them in their outpost. We need him back here in Davenburg as soon as possible, so as to not jeopardize our diplomatic mission. $C, would you be willing to help him finish whatever he started, so that he can return to us? One of the agents stayed back at the southern docks, I am sure he can take you to the island.",
            "芬尼根这个没用的家伙！我敢说，他迟早会因为胡闹把命搭进去。不久前，一群军情七处的特工聚集在码头。我们无意间听到，他们要去西部荒野近海的一座岛上执行危险的任务。那座岛叫巴洛。早在我们定居达文堡之前，那里就一直笼罩在无休无止的雷暴中。库尔提拉斯过去和巴洛岛上的居民有过往来，所以我们对那个地方并不陌生。$B$B可我们这里的水术师芬尼根竟然主动请缨，帮军情七处执行巴洛岛上的任务，现在正和他们一起待在哨站。我们得让他尽快回到达文堡，免得危及我们的外交使命。$C，你愿意去帮他把手头的事做完，好让他回来吗？有一名特工留守在南边的码头，我相信他能带你去岛上。",
        },
        [41879]={
            "My father is one of the finest smiths in all of Grim Reaches, and everyone knows it. I've been trying to earn his respect for years, but no matter what I do, it never seems to measure up to what Margella makes. She's just… better.$B$BBut I've been working on something special—something that might finally change that. A mace, a true masterwork of mine. It's not finished yet, though. It needs something rare, something powerful that will set it apart from every other weapon on the wall.$B$BI've heard that deep below the Stormwrought Ruins on Balor, there are glowing red crystals—Stormwrought Crystals. They're said to carry incredible power, and if I could set one into the mace's head, it might finally prove that I'm a worthy smith too.$B$BIf you're headed to Balor, could you bring one back for me?",
            "我父亲是整个冷酷海岸最优秀的铁匠之一，众所周知。多年来我一直努力赢得他的尊重，但无论我做什么，似乎都比不上玛格拉的技艺。她只是……更胜一筹。$B$B但我一直在研究一件特别的东西——一件或许最终能改变现状的东西。一把钉头锤，我真正的杰作。但它还没有完成。它需要一件稀有的东西，一件威力强大的东西，让它在挂满武器的墙上脱颖而出。$B$B我听说在巴洛的风暴城堡废墟下方的地底深处，有闪闪发光的红色水晶——风暴水晶石。据说它们拥有不可思议的力量，如果我能把其中一颗镶进锤头，或许就能证明我也是个合格的铁匠。$B$B如果你要去巴洛，能帮我带一颗回来吗？",
        },
        [41912]={
            "So this is the crystal you have found on Nar'lan? The item that he paid with his life for? Its surface is crude and surprisingly hot, almost scalding. Even so, there is an air of familiarity about it… Could it be that…?$B$B$n, I have a suspicion on what this crystal might be, but we need confirmation. Please talk to my mentor Riftmaster Ral'pekta outside the chieftain's hut. A man as knowledgeable as him can shine light upon this mystery.",
            "这就是你在纳尔兰身上找到的水晶吗？这就是那个让他付出生命代价的东西？它的表面粗糙不平，热得几乎烫手。然而，我却有一种莫名的熟悉感……难道这是……？$B$B$n，对这块水晶的来历，我已有所猜测，但还需要确认。请去找我的导师——裂隙大师拉尔佩卡谈谈吧，他就在酋长屋外。以他的渊博学识，一定可以揭开这个谜团。",
        },
        [42091]={
            "Narvalis Point stands secure, thanks in no small part to your actions.$B$BThe naga presence in Nendis has been broken, and their commanders lie dead. For the first time since Illidan’s invasion, the ruins may finally be free of their grasp. Still, this victory belongs not only to my sentinels.$B$BThe High Priestess must be informed.$B$BTyrande Whisperwind watches over all our people, and she should know what has been accomplished here. The fall of Illidan’s lieutenants is no small matter.Travel to her and deliver this news.$B$BTell her the Tideblade are broken, and that Narvalis Point still stands vigilant.",
            "纳瓦利斯哨站得以安然无恙，你的行动功不可没。$B$B纳迦在奈迪斯的势力已被击溃，他们的指挥官也已伏诛。自伊利丹入侵以来，这片废墟终于头一次有望挣脱他们的魔爪。不过，这份胜利不应只属于我的哨兵们。$B$B必须把这件事禀告高阶女祭司。$B$B泰兰德·语风时刻关照着所有族人，她应当知晓此地取得的战果。伊利丹麾下副官的覆灭绝非小事。去找到她，告诉她这个好消息。$B$B潮刃已被击溃，而纳瓦利斯哨站依然屹立守望。",
        },
        [42095]={
            "If the corruption in the Grove of the Moon spreads further, we will face more than a handful of misguided druids.$B$BWe will face a wound in the wilds themselves.$B$BSister Mirallun watches over the Grove of the Sun on the Isle of Tyrandas. She is a child of the forest, born of the old woods, and her senses reach far deeper into the living world than ours.$B$BIf something is stirring within these lands, she will know.$B$BTravel to the Grove of the Sun and speak with her. Tell her what you witnessed in the Grove of the Moon.",
            "如果月之林地的腐化进一步蔓延，我们将要面对的，就不仅仅是一小撮误入歧途的德鲁伊了。$B$B我们要面对的，将是荒野本身的一道伤口。$B$B米拉伦守护着泰兰达斯岛上的日之林地。她是森林之女，生于古老的密林，她对这片生机勃勃的世界的感知，远比我们深远得多。$B$B若这片土地上真有什么东西在蠢蠢欲动，她一定会知晓。$B$B前往日之林地，与她谈谈。把你在月之林地所见的一切，都告诉她。",
        },
        [55202]={
            "Well met, $R! Say, you wouldn't happen to be headin' near Dun Agrath, would ya? It's down south east in the mountains near Hawk's Vigil.$B$BLet's just say I lost a bet to me cousin Barltok, and it ain't in a dwarf's nature to leave a debt unpaid. Deliver this keg of my newest homebrew, and, if he's feelin' generous, he might make it worth your while.",
            "幸会，$R！你是不是正巧要去丹阿格拉斯附近？它就在东南方鹰守堡附近的山里。$B$B这么说吧，我打赌输给了表亲巴图克，矮人可不会欠债不还。帮我把这桶新酿的家酿啤酒送过去。要是他心情好，也许会给你点好处。",
        },
        [55204]={
            "You there, I need a report ran to my fellow Captain up in Dun Agrath up in the mountains to the south. You look capable of delivering a message.$B$BThis is of utmost importance, it is urgent and about the matters of trade, commerce and travel through the region of the Wetlands. Take this to him, and with urgency, $C.",
            "那边那位！我得把这份报告送到南边山里的丹阿格拉斯，交给和我同为队长的一位同僚。看样子你能帮我跑这一趟。$B$B这份报告关系到整个湿地的贸易、商业和交通，十万火急。请赶快把它送到他手上，$C。",
        },
        [55215]={
            "Upon first glance Hawk's Vigil may look as if it is the perfect haven to settle, the hills are lush, and the grass is a bright green.$B$BThough, do not let this visage fool you, there are foul deeds going on beneath our very eyes, a taint of magic that has been sensed by some of our most adept.$B$BWe have had murder within our Vigil, and still this growing darkness lingers. Marge Blackwood has taken it upon herself to study and look into these findings of a magical taint and I would like to get to the bottom of this.$B$BReport to her, and see if you can assist in getting to the bottom of this mystery.$B$BMarge can be found within the manor to the north east.",
            "乍一看，鹰守堡似乎是一个完美的避风港，山上郁郁葱葱，遍地青翠。$B$B不过，别被美景蒙蔽了。有人就在我们眼皮底下干着肮脏的勾当。我们中几位最有本事的人已经察觉到了魔法污染。$B$B鹰守堡里发生了谋杀案，这股黑暗势力仍在蔓延。玛吉·布莱克伍德主动承担起调查魔法污染的工作，我也想查个水落石出。$B$B与她联络，看看你能不能帮她解开这个谜团。$B$B你可以在东北方向的庄园里找到玛吉。",
        },
        [60042]={
            "At last, they sent aid!$B$BThere's a large camp full of gnolls led by a mighty gnoll known all over Elwynn as Fedfennel. Rumor has it he's been eaten by his own rivals... I digress. The camp is further up to the north, past Stone Cairn Lake.$B$BIt's tucked away in a distant corner that the guards don't patrol, so the gnolls run rampant out there. Do us all a favor and wipe out a full brigade of them and we'll have at least a week of sound sleep.",
            "终于，有人能帮帮我们了！$B$B有个挤满了豺狼人的大营地，由一个强大的豺狼人领导，整个艾尔文都称其为费德菲尼尔。但是现在有传言说他被自己的竞争对手吃掉了……我离题了。一直往北走，过了石碑湖就是那座营地。$B$B它隐藏在一个偏远的角落，守卫很少去那里巡逻，所以豺狼人在那里非常猖獗。帮我们大家一个忙，把他们一伙都消灭掉，我们至少可以睡一周的好觉。",
        },
        [70057]={
            "I hear Sven has taken shelter in a camp northwest of the Raven Hill Cemetery. I fear he's filled with regrets and anger, both at himself and those who took everything from him.$B$BConsidering we've found this shovel of his among the ruins of his lost home, I think it would be appropriate to see it returned to him.$B$BPlease, be careful when you return this to Sven. He may be relieved to see it, or he might just break it in half in anguish. Who knows.$B$BThank you again, for all you've done.",
            "我听说斯温在乌鸦岭墓地西北方的一处营地里避难。我担心他充满了后悔和愤怒，无论是对他自己还是对那些从他那里夺走一切的人。$B$B考虑到我们在他失落的家园废墟中发现了他的这把铲子，我觉得应该把它还给他。$B$B请把这个还给斯温。要小心，他可能会因为看到它而松了一口气，也可能会痛苦地把它掰成两截。谁知道呢。$B$B再次感谢您所做的一切。",
        },
    },
    progress={
        [40197]={["Speak with Old Greypaw"]="与老灰爪交谈"},
        [41559]={["Red Hops"]="红色啤酒花"},
        [41562]={["Yellow Hops"]="黄色啤酒花"},
        [41637]={["Talk to Ellie"]="和艾莉谈谈",["Talk to Randolph"]="和伦道夫谈谈"},
    },
}

-- Keep the verb, counter and color span outside of the translated label.
local function cn570Progress(labels,x)
    local before,text,after=x:match("^(%s*%d+%s*/%s*%d+%s+)(.-)(%s*)$")
    if not text then before,text,after=x:match("^(%s*)(.-)(:%s*%d+%s*/%s*%d+%s*)$") end
    local prefix,label,suffix=cn51Parts(text or x)
    local zh=labels[label or text or x]
    if zh then return (before or "")..(prefix or "")..zh..(suffix or "")..(after or "") end
    return x
end

local function cn570Review(kind,id,x)
    if not cn8Public(kind) or not cn8Public(id) or not cn8Public(x) or type(kind)~="string"
        or not cn52valid(id) or type(x)~="string" then return x end
    local pair=cn570Quests[kind] and cn570Quests[kind][id]
    if not pair then return cn560Review(kind,id,x) end
    if #x>4096 or x:find("[%z\001\002]") then return x end
    if kind=="progress" then return cn570Progress(pair,x) end
    if x:find("|",1,true) then return x end
    local body=x:gsub("\r\n","\n"):gsub("%$[Bb]","\n")
    local source=pair[1]:gsub("%$[Bb]","\n")
    local target=pair[2]:gsub("%$B","\n")
    if id==41662 and kind=="story" then
        -- One paragraph boundary was shipped as $$B. Accept only that boundary.
        source=source:gsub("%$\n","\n\n")
        body=body:gsub("gnolls%.%$?\nSince the King","gnolls.\n\nSince the King")
    end
    if source==body then return target end
    if id==1274 and kind=="story" then
        local tail=source:match("^Excuse me, %$g sir : madam;(.*)$")
        local word=body:match("^Excuse me, +(%a+) *%.")
        if (word=="sir" or word=="madam") and body:gsub("^Excuse me, +%a+ *","")==tail then
            return (target:gsub("%$g先生:夫人;",word=="sir" and "先生" or "夫人"))
        end
    end
    -- Every reviewed variable quest has exactly one name, class or race.
    -- Match both literal sides, never a partial phrase or arbitrary markup.
    local a,b=source:find("%$[nCR]")
    if not a then return x end
    local size=#body-#source+2
    if size<1 or size>64 or body:sub(1,a-1)~=source:sub(1,a-1)
        or body:sub(a+size)~=source:sub(b+1) then return x end
    local value=body:sub(a,a+size-1)
    if value:find("[|<>%c%%%$]") then return x end
    -- English race/class labels can contain a space (Night Elf). Never relax names.
    if value:find("%s") and (source:sub(a,b)=="$n" or not value:match("^%a+ %a+$")) then return x end
    return (target:gsub("%"..source:sub(a,b),function()return value end))
end
