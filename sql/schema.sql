-- ============================================================
-- FishGame (물고기 게임) Database Schema
-- 기말 프로젝트용 DB 초기화 스크립트
-- ============================================================

CREATE DATABASE IF NOT EXISTS `fishgame_db` DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE `fishgame_db`;

-- 1. 유저 계정 테이블 (TCP 회원가입/로그인용)
CREATE TABLE IF NOT EXISTS `users` (
    `id` INT AUTO_INCREMENT PRIMARY KEY,
    `username` VARCHAR(50) NOT NULL UNIQUE,
    `password_hash` VARCHAR(255) NOT NULL,
    `nickname` VARCHAR(50) NOT NULL,
    `total_games` INT DEFAULT 0,
    `total_wins` INT DEFAULT 0,
    `total_kills` INT DEFAULT 0,
    `total_deaths` INT DEFAULT 0,
    `highest_score` INT DEFAULT 0,
    `created_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
    `updated_at` DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    INDEX `idx_username` (`username`),
    INDEX `idx_nickname` (`nickname`)
) ENGINE=InnoDB;

-- 2. 매치/전적 기록 테이블 (게임 종료 시 비동기 큐로 저장)
CREATE TABLE IF NOT EXISTS `match_records` (
    `id` BIGINT AUTO_INCREMENT PRIMARY KEY,
    `match_id` VARCHAR(64) NOT NULL,
    `user_id` INT NOT NULL,
    `kills` INT DEFAULT 0,
    `deaths` INT DEFAULT 0,
    `items_eaten` INT DEFAULT 0,
    `final_score` INT DEFAULT 0,
    `max_score` INT DEFAULT 0,
    `rank_in_room` INT DEFAULT 1,
    `match_status` VARCHAR(20) DEFAULT 'Normal', -- Normal, Surrendered, OpponentLeft, Aborted
    `played_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
    INDEX `idx_match_id` (`match_id`),
    INDEX `idx_user_id` (`user_id`),
    CONSTRAINT `fk_match_user` FOREIGN KEY (`user_id`) REFERENCES `users` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB;
