/// <summary>Pure roleplay helpers for currency, inventory and progression. Never mutates players, wallets or world state.</summary>
public static class SBRoleplayCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 13, "economy.format", "amount:int symbol?:string prefix?:bool", "string", "Format whole currency with comma grouping and a currency symbol (default $, prefix true)." );
		SBCatalog.Pure( 13, "economy.parse", "text:string symbol?:string", "int", "Parse comma-grouped or plain whole currency text with an optional currency symbol (default $) into an integer." );
		SBCatalog.Pure( 13, "economy.can_afford", "balance:int price:int fee_bps?:int", "bool", "Check whether nonnegative balance covers nonnegative price plus an optional fee in basis points (0-10000, rounded up)." );
		SBCatalog.Pure( 13, "economy.spend", "balance:int price:int fee_bps?:int", "int", "Subtract nonnegative price and optional fee in basis points (0-10000, rounded up) from balance. Fails if insufficient." );
		SBCatalog.Pure( 13, "economy.transfer", "balance:int amount:int tax_bps?:int min_keep?:int", "int", "Validate a positive payment keeping at least min_keep in balance, and return net received after tax_bps (0-10000, rounded down)." );
		SBCatalog.Pure( 13, "economy.tax", "amount:int rate_bps:int exempt?:int", "int", "Compute flat tax rounded down on nonnegative amount above an optional nonnegative exemption at rate_bps (0-10000)." );
		SBCatalog.Pure( 13, "economy.bracket_tax", "income:int thresholds:string rates_bps:string", "int", "Compute marginal progressive tax on nonnegative income over 1-32 ascending text.pack thresholds and matching 0-10000 basis-point rates." );
		SBCatalog.Pure( 13, "economy.salary", "base_pay:int multiplier:number tax_bps?:int bonus?:int", "int", "Compute net payday payout: floor(base_pay * multiplier) + bonus minus tax_bps (0-10000, rounded down)." );
		SBCatalog.Pure( 13, "economy.buy_max", "balance:int unit_price:int limit?:int fee_bps?:int", "int", "Maximum whole units of positive unit_price affordable within balance, capped by limit and including optional fee_bps (0-10000, rounded up)." );
		SBCatalog.Pure( 13, "economy.shop_total", "unit_price:int quantity:int discount_bps?:int tax_bps?:int", "int", "Total cost for unit_price times quantity after discount_bps (rounded down) plus tax_bps on the discounted subtotal (rounded up)." );
		SBCatalog.Pure( 13, "economy.sell_price", "base_price:int condition:number buyback_bps?:int", "int", "Vendor sell-back payout floored to whole currency from base_price, condition in [0,1] and buyback_bps (0-10000, default 5000)." );
		SBCatalog.Pure( 13, "economy.markup", "cost:int margin_bps:int demand?:number", "int", "Rounded merchant price from nonnegative cost, margin_bps (0-100000) and demand multiplier in [0.1,10] (default 1)." );
		SBCatalog.Pure( 13, "economy.exchange", "amount:int rate:number fee_bps?:int", "int", "Convert nonnegative currency at a positive rate (floored), then subtract optional fee_bps (0-10000, rounded up)." );
		SBCatalog.Pure( 13, "economy.interest", "principal:int rate_bps:int periods:int compound?:bool", "int", "Balance after 0-32 periods at rate_bps (0-10000) on nonnegative principal. Compound by default; false for simple interest." );
		SBCatalog.Pure( 13, "economy.loan_payment", "principal:int rate_bps:int periods:int", "int", "Per-period payment rounded up to amortize nonnegative principal over 1-360 periods at rate_bps (0-10000)." );
		SBCatalog.Pure( 13, "economy.split_bill", "total:int weights:string index:int", "int", "Split nonnegative total across 1-32 positive text.pack weights using largest remainders, returning the zero-based member share." );
		SBCatalog.Pure( 13, "economy.upkeep", "assets:int unit_cost:int free_slots:int surcharge_bps?:int", "int", "Asset upkeep beyond free_slots at unit_cost each, plus progressive surcharge_bps (0-10000) per extra asset above the first excess slot." );

		SBCatalog.Pure( 13, "inventory.stacks_needed", "quantity:int max_stack:int", "int", "Minimum inventory slots required to hold nonnegative quantity at positive max_stack." );
		SBCatalog.Pure( 13, "inventory.stack_split", "quantity:int take:int min_keep?:int", "int", "Clamp requested take from nonnegative quantity while preserving at least nonnegative min_keep (default 0)." );
		SBCatalog.Pure( 13, "inventory.merge_stacks", "source:int target:int max_stack:int", "int", "Whole items transferable from nonnegative source into target without exceeding positive max_stack." );
		SBCatalog.Pure( 13, "inventory.total_weight", "counts:string weights:string", "number", "Total weight from equal-length text.pack rows of 1-32 nonnegative counts and unit weights." );
		SBCatalog.Pure( 13, "inventory.can_carry", "current_weight:number item_weight:number quantity:int max_weight:number", "bool", "True when current_weight + quantity * item_weight fits within max_weight, settled exactly on decimal digits." );
		SBCatalog.Pure( 13, "inventory.carry_max", "current_weight:number item_weight:number max_weight:number limit?:int", "int", "Maximum whole units of positive item_weight fitting in max_weight - current_weight, capped by optional limit." );
		SBCatalog.Pure( 13, "inventory.encumbrance", "weight:number soft_limit:number hard_limit:number", "number", "Normalized encumbrance in [0,1]: 0 at or below soft_limit, linear to 1 at hard_limit, clamped above." );
		SBCatalog.Pure( 13, "inventory.dict_count", "bag:string", "int", "Total item units across all entries in a JSON string dictionary bag of nonnegative whole counts." );
		SBCatalog.Pure( 13, "inventory.dict_get", "bag:string item:string", "int", "Read the nonnegative whole count of nonempty item from a JSON dictionary bag, or 0 if absent." );
		SBCatalog.Pure( 13, "inventory.dict_add", "bag:string item:string amount:int max_types?:int max_stack?:int", "string", "Add nonnegative amount of nonempty item to a JSON dictionary bag, enforcing max_types (1-32) and max_stack." );
		SBCatalog.Pure( 13, "inventory.dict_take", "bag:string item:string amount:int", "string", "Remove nonnegative amount of nonempty item from a JSON dictionary bag, deleting zeroed keys. Fails if short." );
		SBCatalog.Pure( 13, "inventory.dict_has_all", "bag:string recipe:string", "bool", "True when a JSON dictionary bag contains at least the nonnegative quantities required by a JSON dictionary recipe." );
		SBCatalog.Pure( 13, "inventory.dict_craft", "bag:string inputs:string output_item:string output_qty:int max_types?:int max_stack?:int", "string", "Atomically deduct JSON dictionary inputs from bag and add output_qty of output_item within max_types (1-32) and max_stack." );
		SBCatalog.Pure( 13, "inventory.slot_add", "slots:string item:string amount:int max_slots:int max_stack:int", "string", "Add amount of item to a text.pack slot row (empty or 'qty item'), filling existing stacks, empty slots and new slots up to max_slots (1-32)." );
		SBCatalog.Pure( 13, "inventory.slot_take", "slots:string item:string amount:int", "string", "Remove amount of item across matching slots in a text.pack slot row, turning depleted slots empty. Fails if short." );
		SBCatalog.Pure( 13, "inventory.slot_count", "slots:string item?:string", "int", "Count total units of item across a text.pack slot row, or all items when item is omitted or empty." );
		SBCatalog.Pure( 13, "inventory.grid_fits", "mask:string cols:int rows:int width:int height:int x:int y:int", "bool", "Check whether width x height fits at (x,y) inside a cols x rows (1-16 each) '.'/'#' occupancy mask (empty mask means all clear)." );
		SBCatalog.Pure( 13, "inventory.grid_place", "mask:string cols:int rows:int width:int height:int x:int y:int fill?:bool", "string", "Set ('#' when fill true, default) or clear ('.' when false) width x height at (x,y) in a cols x rows '.'/'#' grid mask. Fails on overlap or bounds." );

		SBCatalog.Pure( 13, "progress.exp_xp_for_level", "level:int base_xp:number growth:number", "int", "Cumulative XP required to reach level (1-10000) when each step costs base_xp * growth^(L-1), with base_xp >= 1 and growth in [1,10]." );
		SBCatalog.Pure( 13, "progress.exp_level_for_xp", "xp:int base_xp:number growth:number max_level?:int", "int", "Current level (1 to max_level, default 1000, max 10000) for cumulative nonnegative xp on the exponential curve." );
		SBCatalog.Pure( 13, "progress.exp_progress", "xp:int base_xp:number growth:number max_level?:int", "number", "Progress fraction in [0,1] within the current exponential level (1 at max_level)." );
		SBCatalog.Pure( 13, "progress.xp_to_next", "xp:int base_xp:number growth:number max_level?:int", "int", "Remaining XP needed from current nonnegative xp to reach the next exponential level (0 at max_level)." );
		SBCatalog.Pure( 13, "progress.poly_xp_for_level", "level:int base_xp:number power:number", "int", "Cumulative XP required to reach level (1-10000) on a polynomial curve floor(base_xp * (level - 1)^power) with base_xp >= 1 and power in [1,6]." );
		SBCatalog.Pure( 13, "progress.poly_level_for_xp", "xp:int base_xp:number power:number max_level?:int", "int", "Current level (1 to max_level, default 1000, max 10000) for cumulative nonnegative xp on the polynomial curve." );
		SBCatalog.Pure( 13, "progress.tier_for_points", "points:int thresholds:string", "int", "Count of nondecreasing integer thresholds in a 1-32 text.pack row met or exceeded by points." );
		SBCatalog.Pure( 13, "progress.tier_progress", "points:int thresholds:string", "number", "Fraction in [0,1] toward the next threshold across 1-32 strictly increasing integer thresholds in a text.pack row." );
		SBCatalog.Pure( 13, "progress.unlock_level", "level:int prestige:int req_level:int req_prestige?:int", "bool", "Check whether positive level and nonnegative prestige meet req_level and optional req_prestige (default 0)." );
		SBCatalog.Pure( 13, "progress.skill_points", "level:int per_level:int spent:int bonus?:int", "int", "Remaining unspent skill points from (level - 1) * per_level + bonus - spent. Fails if spent exceeds earned." );
		SBCatalog.Pure( 13, "progress.respec_cost", "spent_points:int base_cost:int per_point:int respecs?:int growth_bps?:int", "int", "Currency cost to reset spent_points: (base_cost + spent_points * per_point) compounded over 0-32 prior respecs at growth_bps (0-10000)." );
		SBCatalog.Pure( 13, "progress.prestige_bonus", "prestige:int per_prestige_bps:int max_bps?:int", "number", "XP or income multiplier 1 + min(max_bps, prestige * per_prestige_bps) / 10000 (default max_bps 100000)." );
		SBCatalog.Pure( 13, "progress.prestige_keep", "level:int reset_level:int reward_per_level?:int", "int", "Prestige tokens granted when resetting at level >= reset_level: (level - reset_level + 1) * reward_per_level (default 1)." );
		SBCatalog.Pure( 13, "progress.daily_streak", "streak:int days_since:int max_streak?:int", "int", "Update nonnegative daily streak from whole days elapsed: 0 keeps streak, 1 increments up to max_streak, >1 resets to 1." );
		SBCatalog.Pure( 13, "progress.xp_rate_eta", "remaining_xp:int earned_xp:int seconds:number", "number", "Estimated seconds for remaining_xp at observed earned_xp over positive seconds (0 if remaining is 0, -1 if earned is 0)." );
	}
}
