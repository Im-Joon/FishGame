USE fish_game;

-- Add only missing columns so this migration can be run again safely.
SET @fish_match_stats_columns = CONCAT_WS(', ',
    IF(NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'fish_game' AND table_name = 'match_results' AND column_name = 'kills'
    ), 'ADD COLUMN kills INT NULL', NULL),
    IF(NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'fish_game' AND table_name = 'match_results' AND column_name = 'deaths'
    ), 'ADD COLUMN deaths INT NULL', NULL),
    IF(NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'fish_game' AND table_name = 'match_results' AND column_name = 'max_score'
    ), 'ADD COLUMN max_score INT NULL', NULL),
    IF(NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'fish_game' AND table_name = 'match_results' AND column_name = 'food_count'
    ), 'ADD COLUMN food_count INT NULL', NULL));

SET @fish_match_stats_sql = IF(@fish_match_stats_columns = '',
    'SELECT ''match_results is up to date'' AS status',
    CONCAT('ALTER TABLE fish_game.match_results ', @fish_match_stats_columns));

PREPARE fish_match_stats FROM @fish_match_stats_sql;
EXECUTE fish_match_stats;
DEALLOCATE PREPARE fish_match_stats;

-- Older matches only recorded coins and gems. Other unknown stats remain NULL.
UPDATE fish_game.match_results
SET food_count = coins + gems
WHERE food_count IS NULL;
