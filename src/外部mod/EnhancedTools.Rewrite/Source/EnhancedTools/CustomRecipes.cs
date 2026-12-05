using System.Collections.Generic;
using CUCoreLib.Registries;

namespace EnhancedTools;

public static class CustomRecipes
{
	public static void RegisterCustomRecipes()
	{
		RecipeOverrides.Register(new Recipe
		{
			INT = 14,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "liquidcentrifugev2",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "liquidcentrifuge"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(25f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("nails", 5f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 4f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 4f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 15,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "motorcyclehelmet",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bikehelmet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(25f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("nails", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 10,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "hardwraps",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "doublewraps"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodscraps"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodscraps"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(10f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 8,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "doublewraps",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "limbwraps"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 8,
			category = Recipes.RecipeCategory.Medicine,
			result = new RecipeResult
			{
				id = "bathtowel",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rag"
				},
				new RecipeItem(25f)
				{
					specific = true,
					specificId = "soap",
					isLiquid = true
				},
				new RecipeItem(10f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(20f)
				{
					quality = new CraftingQuality("water", 20f),
					isLiquid = true,
					destroyItem = false
				},
				new RecipeItem(10f)
				{
					quality = new CraftingQuality("disinfectant", 10f),
					isLiquid = true,
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 3,
			category = Recipes.RecipeCategory.Medicine,
			isRepair = true,
			result = new RecipeResult
			{
				id = "bathtowel",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bathtowel"
				},
				new RecipeItem(10f)
				{
					quality = new CraftingQuality("disinfectant", 10f),
					isLiquid = true,
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 16,
			category = Recipes.RecipeCategory.Medicine,
			result = new RecipeResult
			{
				id = "aru",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "autopump"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "aed"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "makeshiftlrd"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "lcdscreen"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "autoinjector"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "medicalsuture"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumrod"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(50f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 6f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 6f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 11,
			category = Recipes.RecipeCategory.Medicine,
			result = new RecipeResult
			{
				id = "advtourniquet",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "tourniquet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 15,
			category = Recipes.RecipeCategory.Medicine,
			result = new RecipeResult
			{
				id = "rehabicepack",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "icepack"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "turbulentcrystalshard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("water", 400f),
					isLiquid = true,
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 10,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "improvedmaterialpouch",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "materialpouch"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(10f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 11,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "materialpouchadvanced",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "improvedmaterialpouch"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodpanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodpanel"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("nails", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(15f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 12,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "militarymaterialpouch",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "materialpouchadvanced"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodpanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 13,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "labmaterialpouch",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "militarymaterialpouch"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumrod"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumrod"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "processedcopper"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(25f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 4f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 11,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "wovenpack",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "slingbag"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(10f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 1f),
					destroyItem = true
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 13,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "explopack",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bigpack"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodpanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodpanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 3f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 15,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "operpack",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "explopack"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "gravbag"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumslab"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumslab"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "processedcopper"
				},
				new RecipeItem(0.5f)
				{
					specific = true,
					specificId = "mediumbattery"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "lightbulb"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(40f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 6f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 3f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 5f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 11,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "expandedbelt",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "belt"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodpanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodpanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "stick"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "stick"
				},
				new RecipeItem(15f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 12,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "lightarmordbelt",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "expandedbelt"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 13,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "labbelt",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "lightarmordbelt"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumrod"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "processedcopper"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(25f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 3f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 4f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 11,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "ivlegpouch",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "saline"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canteen"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 12,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "camolegpouch",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "legpouch"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "foliagebag"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(15f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 13,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "opslegpouch",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "camolegpouch"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(25f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 4f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 13,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "opshydrationlegpouch",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "opslegpouch"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "liquidpouch"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "standardcanteen"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(30f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 9,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "medfanny",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "fannypack"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "medkit"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 11,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "reinforcedmedpack",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "medfanny"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bellyarmor"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 4f),
					destroyItem = false
				},
				new RecipeItem(15f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 14,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "surgicalrig",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "reinforcedmedpack"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(30f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 9,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "clothslipones",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "woodsandals"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(10f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 11,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "trailrunners",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "sneakers"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "scrapmetal"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 13,
			category = Recipes.RecipeCategory.Tools,
			result = new RecipeResult
			{
				id = "refittedwrench1",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "wrench"
				},
				new RecipeItem(0.5f)
				{
					specific = true,
					specificId = "flimsyknife"
				},
				new RecipeItem(0.05f)
				{
					specific = true,
					specificId = "tweezers"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "casing"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "casing"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flammablepowder"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "scrapmetal"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("heatsource", 4f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 10,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "standardcanteen",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canteen"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "canvas"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(10f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 14,
			category = Recipes.RecipeCategory.Tools,
			result = new RecipeResult
			{
				id = "bushwhacker",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "machete"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flimsyknife"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "scrapmetal"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 14,
			category = Recipes.RecipeCategory.Tools,
			result = new RecipeResult
			{
				id = "mattock",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "pickaxe"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flimsyknife"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "rope"
				},
				new RecipeItem(15f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 17,
			category = Recipes.RecipeCategory.Tools,
			result = new RecipeResult
			{
				id = "enhancedmachete",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniummachete"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumrod"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumrod"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "processedcopper"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "lightbulb"
				},
				new RecipeItem(0.25f)
				{
					specific = true,
					specificId = "smallbattery"
				},
				new RecipeItem(0.8f)
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0.8f)
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(30f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 3f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 17,
			category = Recipes.RecipeCategory.Tools,
			result = new RecipeResult
			{
				id = "enhancedpickaxe",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumpickaxe"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "processedcopper"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "lightbulb"
				},
				new RecipeItem(0.25f)
				{
					specific = true,
					specificId = "smallbattery"
				},
				new RecipeItem(0.8f)
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0.8f)
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrapcube"
				},
				new RecipeItem(40f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 4f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 14,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "autocharger",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "handcrank"
				},
				new RecipeItem(0.6f)
				{
					specific = true,
					specificId = "smallbattery"
				},
				new RecipeItem(0.4f)
				{
					specific = true,
					specificId = "mediumbattery"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "processedcopper"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("engineering", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 12,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "gravbagv2",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "gravbag"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largebattery"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "nails"
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 12,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "heatingcage",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "lantern"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "titaniumsheet"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 2f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 10,
			category = Recipes.RecipeCategory.Tools,
			isRepair = true,
			result = new RecipeResult
			{
				id = "refittedwrench1",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "refittedwrench1"
				},
				new RecipeItem(0.25f)
				{
					specific = true,
					specificId = "scrapmetal"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scraptube"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "casing"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "casing"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("nails", 5f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("hammering", 4f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("heatsource", 1f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 5,
			category = Recipes.RecipeCategory.Utilities,
			isRepair = true,
			result = new RecipeResult
			{
				id = "heatingcage",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "heatingcage"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "charcoal"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "charcoal"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "charcoal"
				},
				new RecipeItem(10f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 13,
			category = Recipes.RecipeCategory.Medicine,
			result = new RecipeResult
			{
				id = "rapidchestdrain",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0.5f)
				{
					specific = true,
					specificId = "chestdrain",
					destroyItem = true
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "syringe",
					destroyItem = true
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel",
					destroyItem = true
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "scrappanel",
					destroyItem = true
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass",
					destroyItem = true
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "flexiglass",
					destroyItem = true
				},
				new RecipeItem
				{
					specific = true,
					specificId = "circuitboard",
					destroyItem = true
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "bundleofwires",
					destroyItem = true
				},
				new RecipeItem(20f)
				{
					specific = true,
					specificId = "biochem",
					isLiquid = true
				},
				new RecipeItem(100f)
				{
					quality = new CraftingQuality("water", 100f),
					isLiquid = true,
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("modification", 1f),
					destroyItem = false
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("cutting", 2f),
					destroyItem = false
				}
			}
		});
		RecipeOverrides.Register(new Recipe
		{
			INT = 8,
			category = Recipes.RecipeCategory.Utilities,
			result = new RecipeResult
			{
				id = "diverope",
				amount = 1,
				isLiquid = false,
				resultCondition = 1f
			},
			items = new List<RecipeItem>
			{
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "climbingrope"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "largecarcass"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "string"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "plasticchunk"
				},
				new RecipeItem(0f)
				{
					specific = true,
					specificId = "glowplantfruit"
				},
				new RecipeItem(0f)
				{
					quality = new CraftingQuality("nails", 1f),
					destroyItem = false
				}
			}
		});
	}
}
