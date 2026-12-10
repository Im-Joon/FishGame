CREATE DATABASE IF NOT EXISTS fish_game
    CHARACTER SET utf8mb4
    COLLATE utf8mb4_0900_ai_ci;

USE fish_game;

CREATE TABLE IF NOT EXISTS players (
    id INT AUTO_INCREMENT PRIMARY KEY,
    nickname VARCHAR(20) NOT NULL UNIQUE,
    best_score INT NOT NULL DEFAULT 0,
    total_score BIGINT NOT NULL DEFAULT 0,
    games_played INT NOT NULL DEFAULT 0,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    last_login_at DATETIME NULL,
    INDEX idx_best_score (best_score),
    INDEX idx_rank (best_score DESC, id)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS player_credentials (
    player_id INT NOT NULL PRIMARY KEY,
    login_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL UNIQUE,
    password_salt BINARY(16) NOT NULL,
    password_hash BINARY(32) NOT NULL,
    password_iterations INT NOT NULL,
    CONSTRAINT fk_player_credentials_player
        FOREIGN KEY (player_id) REFERENCES players(id)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS matches (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    started_at DATETIME NOT NULL,
    ended_at DATETIME NULL
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS match_results (
    match_id BIGINT NOT NULL,
    player_id INT NOT NULL,
    score INT NOT NULL,
    ranking INT NOT NULL,
    coins INT NOT NULL DEFAULT 0,
    gems INT NOT NULL DEFAULT 0,
    kills INT NULL,
    deaths INT NULL,
    max_score INT NULL,
    food_count INT NULL,
    PRIMARY KEY (match_id, player_id),
    FOREIGN KEY (match_id) REFERENCES matches(id),
    FOREIGN KEY (player_id) REFERENCES players(id)
) ENGINE=InnoDB;
